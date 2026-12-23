import { TurnFault, providerFault } from "./failures.mjs";
import prompt from "../QoLInc/ExecutivePrompt.json" with { type: "json" };

// A runaway loop must eventually stop, even if the provider replies instantly.
export const emergencyCallLimit = 12;

function instructions(traits = []) {
  const profiles = [...new Set(traits)]
    .filter(key => typeof key === "string" && Object.hasOwn(prompt.traits, key))
    .map(key => key + " — " + prompt.traits[key]);
  return [...profiles, prompt.meeting, prompt.facts, prompt.rehearsal, prompt.challenge].join("\n\n");
}

export const planLimits = { strategy: 360, checkpoint: 180, lessons: 240 };

export function validLine(value, maxLength, minLength = 0) {
  return typeof value === "string" && value.length >= minLength && value.length <= maxLength &&
    value === value.trim() && value.isWellFormed() && (value === "" || /[^\s\p{Cf}]/u.test(value)) && !/[\p{Cc}\u2028\u2029]/u.test(value);
}

function tool(name, description, properties = {}) {
  return {
    name, description,
    parameters: { type: "object", properties, required: Object.keys(properties), additionalProperties: false },
  };
}

function operationTools({ launches, campaigns, research, candidates }, action) {
  const tools = [];
  function offer(name, description, rows, eligible = () => true, amount) {
    // IDs are local to the actor and report section. Ambiguous IDs aren't offers.
    const ids = [];
    for (const [id, matches] of Map.groupBy(rows, row => row.id)) {
      if (Number.isSafeInteger(id) && id > 0 && id <= 0xffffffff && matches.length === 1 && eligible(matches[0])) ids.push(id);
    }
    if (!ids.length) return;
    const target = { type: "integer", enum: ids };
    tools.push(action(name, description, amount ? { target, amount } : { target }));
  }
  offer("release", "Request release of a launch on the next simulation tick. Incomplete work incurs a penalty.",
    launches, launch => launch.canRelease === true);
  offer("delay", "Postpone a launch. Remaining work and ongoing costs are preserved.",
    launches, launch => Number.isInteger(launch.maxDelay) && launch.maxDelay > 0 && launch.maxDelay <= 3,
    { type: "integer", minimum: 1, maximum: 3, description: "Months to add, up to this launch's maxDelay." });
  offer("promote", "Fund one additional postlaunch campaign using its campaign id.",
    campaigns, campaign => Number.isInteger(campaign.maxBudget) && campaign.maxBudget > 0 && campaign.maxBudget <= 0xffffffff,
    { type: "integer", minimum: 1, description: "Whole dollars to spend, up to this campaign's maxBudget." });
  if (!research.some(row => row.id === 0 && row.patent)) {
    offer("research", "Start native R&D with ongoing costs, not a free grant. Replaces any ongoing research shown, " +
      "losing its progress. Patent work cannot be replaced.", research);
  }
  offer("appoint", "Replace yourself as executive with an eligible unemployed designer from candidates. " +
    "Pays hiringCost. Your successor takes over next meeting with an independent plan.", candidates);
  return tools;
}

function line(description, maxLength, nonempty) {
  return {
    type: "string", minLength: nonempty ? 1 : 0, maxLength,
    description: `${description} One trimmed line, at most ${maxLength} UTF-16 code units.` +
      (nonempty ? "" : ' Use "" to preserve.'),
  };
}

export function validEquityTerms({ side, ticket, shares, total, maxTotal, deadline }) {
  const uint = n => Number.isInteger(n) && n >= 0 && n <= 0xffffffff;
  if (![ticket, shares, total, maxTotal].every(uint)) return false;
  if (side === "sell" || side === "buy_private") return !ticket && !shares && !total && !maxTotal && deadline === "";
  return (side === "incoming" || side === "sent") && ticket > 0 && shares > 0 && total > 0 &&
    typeof deadline === "string" && /^(0[1-9]|1[0-2])\/\d{4}$/.test(deadline);
}

const investmentSides = new Map([
  ["buy", undefined], ["buy_private", "buy_private"], ["sell", "sell"], ["accept", "incoming"], ["decline", "incoming"],
  ["counter", "incoming"], ["withdraw", "sent"],
]);

function eligibleInvestment(kind, row) {
  if (row.side !== investmentSides.get(kind)) return false;
  if (kind === "accept") return row.total <= row.maxTotal;
  if (kind === "counter") return row.maxTotal > 1 || (row.maxTotal === 1 && row.total !== 1);
  return true;
}

function investmentTools(rows, action) {
  const tools = [];
  const target = { type: "integer", minimum: 1, maximum: 0xffffffff, description: "Row id from list_investments, not ticket." };
  function offer(kind, description, amount) {
    if (rows.some(row => eligibleInvestment(kind, row))) {
      tools.push(action(kind, description, amount ? { target, amount } : { target }));
    }
  }
  const shares = { type: "integer", minimum: 1, maximum: 0xffffffff, description: "Shares, up to maxShares." };
  offer("buy_private", "Buy immediately from private investors at up to the quote price.", shares);
  offer("buy", "Offer to buy from a quote (no side) at the rounded market total. No immediate transfer.", shares);
  offer("sell", "Offer to sell from a sell row at the rounded market total. No immediate transfer.", shares);
  offer("accept", "Accept an incoming proposal at its stated shares and total.");
  offer("decline", "Decline an incoming proposal.");
  offer("counter", "Counter an incoming proposal for the same shares.", {
    type: "integer", minimum: 1, maximum: 0xffffffff, description: "New whole-dollar total, different from total and at most maxTotal.",
  });
  offer("withdraw", "Withdraw a sent proposal.");
  return tools;
}

function meetingTools({ actor, continuity }, reports, seen) {
  const firstPlan = !continuity?.strategy || !continuity?.checkpoint;
  const minutes = {
    note: line("Public board minute with next meeting's intent.", 140, true),
    strategy: line("Long-term ambition and concrete approach.", planLimits.strategy, firstPlan),
    checkpoint: line("Next testable milestone and date or trigger.", planLimits.checkpoint, firstPlan),
    lessons: line("Durable observations, including rival relationships.", planLimits.lessons, false),
  };
  function action(name, description, properties = {}) {
    return tool(name, description, { ...properties, ...minutes });
  }
  const tools = [
    tool("inspect_stores", "Read all open stores, their market shares (0–1) and cuts in basis points."),
    tool("list_investments", "Read buy quotes, sell opportunities and incoming or sent proposals to unlock share actions. " +
      "Price is per share; total and maxTotal are whole dollars. Owned is your stake (0–1)."),
    action("hold", "Wait this month. State what waiting gains and a specific trigger to act."),
  ];
  if (seen.has("list_investments")) tools.push(...investmentTools(reports.list_investments, action));
  const { releases, projects } = reports.inspect_portfolio;
  const { markets, opportunities } = reports.research_markets;
  if (releases.length || projects.length) tools.push(tool("inspect_portfolio",
    "Read your releases (price in dollars, minimum and maximum in cents, id 0 is read-only) and projects (queued or expected MM/YYYY)."));
  if (markets.length || opportunities.length) tools.push(tool("research_markets",
    "Read total active users by category, your recognition, the most-used product and its price in dollars, plus development opportunities. Empty predecessor means new IP."));
  if (Object.values(reports.inspect_operations).some(rows => rows.length)) tools.push(tool("inspect_operations",
    "Inspect launches (scheduledMonths = calendar months until launch), campaigns, R&D (id 0 ongoing; monthlyWages estimated), " +
    "current lead (staff.focus = remaining capacity) and successors. Unlock release, delay, promote, research or appoint where offered. " +
    "Ledger: signed dollars for the most recent closed month (latest) and preceding month (prior only if periods=2). " +
    "Balance is closing cash, not a flow. Cashflow isn't profit. Only Sales are sales. Deals mix publisher funding and IP. " +
    "Separate Intercompany, Loan, Stocks and Dividends from operations. Salaries include development and research; Bills include taxes."));
  if (seen.has("inspect_operations")) tools.push(...operationTools(reports.inspect_operations, action));
  if (seen.has("research_markets") && opportunities.length) {
    tools.push(action("develop", "Queue a product or sequel. Premarketing can cost up to 10% of cash immediately; production has ongoing costs once capacity opens.", {
      target: { type: "integer", minimum: 1, description: "Opportunity id from research_markets." },
    }));
  }
  if (seen.has("inspect_portfolio") && releases.some(release => release.id > 0)) {
    tools.push(action("reprice", "Change the price of one of your releases.", {
      target: { type: "integer", minimum: 1, description: "Positive release id from inspect_portfolio." },
      amount: { type: "integer", minimum: 0, description: "New price in cents, within this release's minimum and maximum." },
    }));
  }
  if (Number.isSafeInteger(actor.cut)) {
    const minimum = Math.max(500, actor.cut - 200);
    const maximum = Math.min(3000, actor.cut + 200);
    if (minimum > maximum) return tools;
    tools.push(action("cut", "Change your store fee by at most 200 basis points. Use hold to keep it unchanged.", {
      amount: { type: "integer", description: "New fee in basis points.", minimum, maximum },
    }));
  }
  return tools;
}

function checkCall(call, tools, ids) {
  const tool = tools.find(t => t.name === call.name);
  if (!tool) throw new TurnFault("tool");
  if (typeof call.id !== "string" || !call.id.trim() || ids.has(call.id)) throw new TurnFault("id");
  ids.add(call.id);

  // Pi can return {} with argumentsError for malformed JSON, even for no-argument tools.
  const args = call.arguments;
  const { required, properties } = tool.parameters;
  if (call.argumentsError !== undefined) throw new TurnFault("json");
  if (!args || Object.getPrototypeOf(args) !== Object.prototype ||
      Reflect.ownKeys(args).length !== required.length) {
    throw new TurnFault("arguments");
  }
  for (const key of required) {
    const property = Object.getOwnPropertyDescriptor(args, key);
    if (!property?.enumerable || !Object.hasOwn(property, "value")) throw new TurnFault("arguments");
    const value = property.value;
    const { type, minimum = -Infinity, maximum = Infinity, minLength, maxLength, enum: choices } = properties[key];
    if (type === "string") {
      if (!validLine(value, maxLength, minLength))
        throw new TurnFault(typeof value === "string" && value.length > maxLength ? key + "Length" : key);
    } else if (!Number.isSafeInteger(value) || value < minimum || value > maximum || (choices && !choices.includes(value))) {
      throw new TurnFault(key);
    }
  }
}

function decision({ name: kind, arguments: args }, actor, reports) {
  const { target = 0, amount = 0, note, strategy, checkpoint, lessons } = args;
  if (kind === "cut" && amount === actor.cut) throw new TurnFault("amount");
  if (investmentSides.has(kind)) {
    const matches = reports.list_investments.filter(row => row.id === target);
    const [row] = matches;
    if (matches.length !== 1 || !eligibleInvestment(kind, row) ||
        (kind === "buy" ? row.buyer !== actor.id : row.actorId !== actor.id || !validEquityTerms(row))) {
      throw new TurnFault("quote");
    }
    if ((kind === "buy" || kind === "buy_private" || kind === "sell") && (!Number.isInteger(row.maxShares) || amount > row.maxShares))
      throw new TurnFault("quote");
    if (kind === "counter" && (amount > row.maxTotal || amount === row.total)) throw new TurnFault("amount");
  }
  if (kind === "develop" && reports.research_markets.opportunities.filter(item => item.id === target).length !== 1) {
    throw new TurnFault("target");
  }
  if (kind === "reprice") {
    const matches = reports.inspect_portfolio.releases.filter(item => item.id === target);
    if (matches.length !== 1) throw new TurnFault("target");
    const { minimum, maximum, price } = matches[0];
    // PriceOrder compares single-precision dollars, not rounded display cents.
    if (!Number.isSafeInteger(minimum) || !Number.isSafeInteger(maximum) || amount < minimum || amount > maximum ||
        Math.fround(Math.fround(amount) / 100) === Math.fround(price)) throw new TurnFault("amount");
  }
  // checkCall already matched a unique, eligible target via the tool's enum.
  const { launches, campaigns } = reports.inspect_operations;
  if (kind === "delay" && amount > launches.find(row => row.id === target).maxDelay) throw new TurnFault("amount");
  if (kind === "promote" && amount > campaigns.find(row => row.id === target).maxBudget) throw new TurnFault("amount");
  return { kind, target, amount, note, strategy, checkpoint, lessons };
}

// Replay uses the same tool availability, offer limits and call validation as a live turn.
export function validateRecordedOrder(briefing, consulted, order) {
  const reports = {
    inspect_stores: [], list_investments: [], inspect_portfolio: { releases: [], projects: [] },
    research_markets: { markets: [], opportunities: [] }, inspect_operations: {},
  };
  const seen = new Set();
  for (const { name, data } of consulted) {
    if (!Object.hasOwn(reports, name) || seen.has(name)) throw new Error("Invalid report");
    reports[name] = data;
    seen.add(name);
  }
  const tools = meetingTools(briefing, reports, seen);
  const schema = tools.find(t => t.name === order.kind)?.parameters;
  if (!schema) throw new Error("Unavailable order");
  const args = Object.fromEntries(schema.required.map(key => [key, order[key]]));
  const call = { id: "review", name: order.kind, arguments: args };
  checkCall(call, tools, new Set());
  decision(call, briefing.actor, reports);
}

export async function decide(snapshot, actor, complete, signal, trace) {
  const own = (rows = []) => rows.filter(row => row.actorId === actor.id);
  const releases = own(snapshot.releases);
  const projects = own(snapshot.projects);
  const opportunities = own(snapshot.opportunities);
  const research = own(snapshot.research);
  const reports = {
    inspect_stores: snapshot.stores,
    list_investments: snapshot.quotes.filter(quote => quote.buyer === actor.id).concat(own(snapshot.equity)),
    inspect_portfolio: { releases, projects },
    research_markets: { markets: own(snapshot.markets), opportunities },
    inspect_operations: {
      ledger: own(snapshot.ledger), launches: own(snapshot.launches), campaigns: own(snapshot.campaigns),
      research, staff: own(snapshot.staff), candidates: own(snapshot.candidates),
    },
  };
  const briefing = {
    month: snapshot.month, actor, financial: own(snapshot.financials)[0] ?? null,
    continuity: own(snapshot.continuity)[0] ?? null, projects, research: research.filter(row => row.id === 0),
    holdings: own(snapshot.holdings).sort((a, b) => b.value - a.value).slice(0, 8),
    tradeNews: own(snapshot.tradeNews).map(row => row.text),
    counts: { projects: projects.length, releases: releases.length, opportunities: opportunities.length },
  };
  // Never journal assistant messages, provider errors or hidden reasoning.
  if (trace) trace.briefing = briefing;
  const systemPrompt = instructions(actor.traits);
  const seen = new Set();
  const ids = new Set();
  let messages = [{ role: "user", content: JSON.stringify(briefing), timestamp: Date.now() }];

  for (let attempt = 1; attempt <= emergencyCallLimit; attempt++) {
    signal?.throwIfAborted();
    const tools = meetingTools(briefing, reports, seen);
    if (trace) trace.calls = attempt;
    const reply = await complete({ systemPrompt, messages, tools }, signal);
    signal?.throwIfAborted();
    if (reply?.stopReason === "length") throw new TurnFault("length");
    if (reply?.errorMessage || reply?.stopReason === "error") throw providerFault(reply);
    if (reply?.role !== "assistant" || !["toolUse", "stop"].includes(reply.stopReason) || !Array.isArray(reply.content)) {
      throw new TurnFault("response");
    }
    const calls = reply.content.filter(block => block.type === "toolCall");
    if (!calls.length) throw new TurnFault("missing");
    for (const call of calls) checkCall(call, tools, ids);
    if (calls.some(call => !Object.hasOwn(reports, call.name))) {
      if (calls.length !== 1) throw new TurnFault("mixed");
      return decision(calls[0], actor, reports);
    }
    for (const { name } of calls) {
      if (trace && !seen.has(name)) trace.reports.push({ name, data: reports[name] });
      seen.add(name);
    }
    messages = [...messages, reply, ...calls.map(call => ({
      role: "toolResult", toolCallId: call.id, toolName: call.name, isError: false, timestamp: Date.now(),
      content: [{ type: "text", text: JSON.stringify(reports[call.name]) }],
    }))];
  }
  throw new TurnFault("budget");
}
