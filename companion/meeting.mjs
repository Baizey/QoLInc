import { isUtf8 } from "node:buffer";
import { issueText, providerFault, TurnFault } from "./failures.mjs";
import { decide, planLimits, validEquityTerms, validLine } from "./executive.mjs";

export const concurrentExecutives = 24;
const encode = s => Buffer.from(s).toString("base64");
function text(s) {
  const bytes = Buffer.from(s, "base64");
  if (bytes.toString("base64") !== s || !isUtf8(bytes)) throw new Error("Invalid market text");
  return bytes.toString("utf8");
}
function planField(s, maxLength) {
  const value = text(s);
  if (!validLine(value, maxLength)) throw new Error("Invalid plan field");
  return value;
}
function history(s) {
  const actions = s ? text(s).split("\n") : [];
  if (actions.length > 6 || actions.includes("")) throw new Error("Invalid action history");
  return actions;
}
function number(s) {
  if (!/^[+-]?\d+(?:\.\d+)?(?:[Ee][+-]?\d+)?$/.test(s) || !Number.isFinite(Number(s)))
    throw new Error("Invalid market figure");
  return Number(s);
}
function positive(s) {
  const value = number(s);
  if (value <= 0) throw new Error("Invalid positive market figure");
  return value;
}
function month(s) {
  if (!/^(0[1-9]|1[0-2])\/\d{4}$/.test(s)) throw new Error("Invalid market month");
  return s;
}
function uint(s, minimum = 0, maximum = 0xffffffff) {
  const value = Number(s);
  if (!/^\d+$/.test(s) || value < minimum || value > maximum) throw new Error("Invalid market integer");
  return value;
}
function flag(s) {
  if (s !== "0" && s !== "1") throw new Error("Invalid market flag");
  return s === "1";
}

function receipt(line) {
  const [, receiptFor, , mode, payload] = line.split(":");
  const decoded = text(payload);
  if (!decoded.endsWith("\n")) throw new Error("Incomplete meeting receipt");
  const results = decoded.slice(0, -1).split("\n").map(row => {
    const fields = row.split("\t");
    const [actor, status, detail, cash] = fields;
    if (fields.length !== 4 || !["applied", "held", "rejected", "error", "skipped"].includes(status) ||
        (cash === "") !== (status === "skipped")) throw new Error("Invalid meeting result");
    return { actorId: uint(actor), status, detail: text(detail), cash: cash === "" ? null : number(cash) };
  });
  if (new Set(results.map(r => r.actorId)).size !== results.length)
    throw new Error("Invalid receipt roster");
  return { receiptFor, results, last: mode === "last" };
}

// Mirror Meeting.cs. Read only the single complete line belonging to our session.
export function request(settings, session) {
  const line = /^\[IntrigueRequest\]\r?\n([^\r\n]+)\r?\n/m.exec(settings)?.[1];
  if (!line || !line.startsWith(session + ":")) return null;
  if (line.length > 8 * 1024 * 1024) throw new Error("Oversized meeting envelope");
  if (/^[a-f0-9]{32}:[a-f0-9]{32}:receipt:(more|last):[A-Za-z0-9+/]+=*$/.test(line)) return receipt(line);
  if (!/^[a-f0-9]{32}:[a-f0-9]{32}:[A-Za-z0-9+/]+=*$/.test(line)) throw new Error("Invalid meeting envelope");
  const [, id, payload] = line.split(":");
  const snapshot = {
    actors: [], stores: [], quotes: [], equity: [], tradeNews: [], markets: [], releases: [], projects: [], opportunities: [], financials: [],
    ledger: [], launches: [], campaigns: [], research: [], staff: [], candidates: [], continuity: [], holdings: [],
  };
  const rows = text(payload).replace(/\n$/, "").split("\n");
  for (const row of rows) {
    const [tag, ...f] = row.split("\t");
    if (tag === "month" && f.length === 1) snapshot.month = month(f[0]);
    else if (tag === "store" && f.length === 4) snapshot.stores.push({
      owner: text(f[0]), name: text(f[1]), share: number(f[2]), cut: number(f[3]),
    });
    else if (tag === "actor" && f.length === 10) snapshot.actors.push({
      id: uint(f[0]), name: text(f[1]), lead: text(f[2]), traits: text(f[3]).split("\n").filter(Boolean),
      creativity: number(f[4]), savvy: number(f[5]), cash: number(f[6]), fans: number(f[7]),
      cut: f[8] === "-1" ? null : number(f[8]), memory: text(f[9]),
    });
    else if (tag === "continuity" && f.length === 7) snapshot.continuity.push({
      actorId: uint(f[0]), strategy: planField(f[1], planLimits.strategy), checkpoint: planField(f[2], planLimits.checkpoint),
      lessons: planField(f[3], planLimits.lessons), revised: f[4] ? month(f[4]) : "", lastAttempt: text(f[5]), actions: history(f[6]),
    });
    else if (tag === "holding" && f.length === 5) snapshot.holdings.push({
      actorId: uint(f[0]), issuer: text(f[1]), stake: positive(f[2]), price: number(f[3]), value: number(f[4]),
    });
    else if (tag === "quote" && f.length === 9) snapshot.quotes.push({
      id: number(f[0]), buyer: number(f[1]), issuer: text(f[2]), holder: text(f[3]), price: number(f[4]),
      maxShares: number(f[5]), totalShares: number(f[6]), fans: number(f[7]), owned: number(f[8]),
    });
    else if (tag === "equity" && f.length === 16) {
      const row = {
        actorId: uint(f[0]), id: uint(f[1], 1), side: f[2], issuer: text(f[3]), holder: text(f[4]), buyerName: text(f[5]),
        price: number(f[6]), maxShares: uint(f[7]), totalShares: uint(f[8]), fans: number(f[9]), owned: number(f[10]),
        ticket: uint(f[11]), shares: uint(f[12]), total: uint(f[13]), maxTotal: uint(f[14]), deadline: f[15],
      };
      if (!validEquityTerms(row)) throw new Error("Invalid equity terms");
      snapshot.equity.push(row);
    }
    else if (tag === "tradeNews" && f.length === 2) snapshot.tradeNews.push({ actorId: uint(f[0]), text: text(f[1]) });
    else if (tag === "market" && f.length === 8) snapshot.markets.push({
      actorId: uint(f[0]), category: text(f[1]), recognition: number(f[2]), totalUsers: number(f[3]),
      leader: text(f[4]), topProduct: text(f[5]), topUsers: number(f[6]), topPrice: number(f[7]),
    });
    else if (tag === "release" && f.length === 13) snapshot.releases.push({
      actorId: uint(f[0]), id: uint(f[1]), category: text(f[2]), name: text(f[3]), users: number(f[4]),
      lifetimeUnits: number(f[5]), price: number(f[6]), minimum: uint(f[7]), maximum: uint(f[8]), subscription: flag(f[9]),
      ...(f[10] === "" ? {} : { lastMonthUnits: number(f[10]) }),
      ...(f[11] === "" ? {} : { priorMonthUnits: number(f[11]) }), lifetimeProfit: number(f[12]),
    });
    else if (tag === "project" && f.length === 5) snapshot.projects.push({
      actorId: uint(f[0]), category: text(f[1]), name: text(f[2]), status: text(f[3]),
      ...(f[4] === "" ? {} : { estimatedMonthlyCost: number(f[4]) }),
    });
    else if (tag === "opportunity" && f.length === 4) snapshot.opportunities.push({
      actorId: uint(f[0]), id: uint(f[1], 1), category: text(f[2]), predecessor: text(f[3]),
    });
    else if (tag === "financial" && f.length === 3) snapshot.financials.push({
      actorId: uint(f[0]), delta: number(f[1]), months: uint(f[2]),
    });
    else if (tag === "ledger" && f.length === 5) snapshot.ledger.push({
      actorId: uint(f[0]), category: text(f[1]), latest: number(f[2]), prior: number(f[3]), periods: uint(f[4], 1, 2),
    });
    else if (tag === "launch" && f.length === 8) snapshot.launches.push({
      actorId: uint(f[0]), id: uint(f[1], 1), name: text(f[2]), due: month(text(f[3])), remainingWork: number(f[4]),
      scheduledMonths: uint(f[5]), canRelease: flag(f[6]), maxDelay: uint(f[7], 0, 3),
    });
    else if (tag === "campaign" && f.length === 5) snapshot.campaigns.push({
      actorId: uint(f[0]), id: uint(f[1], 1), name: text(f[2]), awareness: number(f[3]), maxBudget: uint(f[4]),
    });
    else if (tag === "research" && f.length === 7) snapshot.research.push({
      actorId: uint(f[0]), id: uint(f[1]), spec: text(f[2]), year: uint(f[3]), eta: month(text(f[4])),
      patent: flag(f[5]), monthlyWages: positive(f[6]),
    });
    else if (tag === "staff" && f.length === 4) snapshot.staff.push({
      actorId: uint(f[0]), age: number(f[1]), monthlySalary: number(f[2]), focus: number(f[3]),
    });
    else if (tag === "candidate" && f.length === 6) snapshot.candidates.push({
      actorId: uint(f[0]), id: uint(f[1], 1), age: number(f[2]), creativity: number(f[3]),
      monthlySalary: number(f[4]), hiringCost: number(f[5]),
    });
    else throw new Error("Invalid market record");
  }
  const ids = new Set(snapshot.actors.map(actor => actor.id));
  if (!snapshot.month || !ids.size || ids.size !== snapshot.actors.length)
    throw new Error("Invalid meeting roster");
  for (const rows of [snapshot.continuity, snapshot.holdings, snapshot.equity, snapshot.tradeNews,
    snapshot.markets, snapshot.releases, snapshot.projects, snapshot.opportunities,
    snapshot.financials, snapshot.ledger, snapshot.launches, snapshot.campaigns, snapshot.research, snapshot.staff, snapshot.candidates]) {
    if (rows.some(row => !ids.has(row.actorId))) throw new Error("Invalid market actor");
  }
  for (const [name, rows] of [["continuity", snapshot.continuity], ["financial", snapshot.financials], ["lead", snapshot.staff]]) {
    if (new Set(rows.map(row => row.actorId)).size !== rows.length) throw new Error(`Duplicate ${name} record`);
  }
  return { id, snapshot };
}

export async function convene(snapshot, complete, signal, record = false) {
  const failures = [];
  async function ask(context, turnSignal) {
    try { return await complete(context, turnSignal); }
    catch (error) { throw providerFault(error); }
  }
  const turns = record ? snapshot.actors.map(() => ({ reports: [], order: null })) : undefined;
  const rows = new Array(snapshot.actors.length);
  async function run(actor, index) {
    const trace = turns?.[index];
    const timeout = AbortSignal.timeout(110_000);
    try {
      // Queueing time does not consume this executive's deadline. Stop still
      // applies to both the active conversations and everyone waiting.
      const turnSignal = signal ? AbortSignal.any([signal, timeout]) : timeout;
      const order = await decide(snapshot, actor, ask, turnSignal, trace);
      if (trace) trace.order = order;
      return [actor.id, order.kind, order.target, order.amount, encode(order.note),
        encode(order.strategy), encode(order.checkpoint), encode(order.lessons)].join("\t");
    } catch (error) {
      const issue = timeout.aborted ? "timeout" : error instanceof TurnFault ? error.code : "internal";
      failures.push({ actorId: actor.id, issue });
      if (trace) trace.issue = issue;
      return [actor.id, "error", 0, 0, encode(issueText(issue)), "", "", ""].join("\t");
    }
  }
  let next = 0;
  async function worker() {
    while (next < rows.length && !signal?.aborted) {
      const index = next++;
      rows[index] = await run(snapshot.actors[index], index);
    }
  }
  // Preserve roster order for conflicting game actions, regardless of latency.
  await Promise.all(Array.from({ length: Math.min(concurrentExecutives, rows.length) }, worker));
  if (signal?.aborted) return null; // No partial result or journal after Stop.
  return { failed: failures.length > 0, failures, payload: encode(rows.join("\n")), turns };
}
