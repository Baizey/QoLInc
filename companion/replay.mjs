import { constants, open } from "node:fs/promises";

import { maxEventBytes, pairReceipt, quote } from "./journal.mjs";
import { validateRecordedOrder } from "./executive.mjs";
import { issueText } from "./failures.mjs";

function check(ok) {
  if (!ok) throw new Error("Invalid journal");
}

function append(meetings, line) {
  const event = JSON.parse(line);
  const { meetingId, model, source, turns } = event;
  check(typeof meetingId === "string" && /^[a-f0-9]{32}$/.test(meetingId));
  if (event.event === "receipt") {
    const meeting = meetings.at(-1);
    check(meeting);
    meeting.results = pairReceipt(meeting, event);
    return;
  }
  check(event.event === "proposals" && meetings.length < 12 && !meetings.some(m => m.meetingId === meetingId));
  check(["game", "rehearsal"].includes(source) && typeof model === "string" && model.length);
  check(!meetings.length || (source === meetings[0].source && model === meetings[0].model));
  check(Array.isArray(turns) && turns.length > 0);
  const { month } = turns[0].briefing;
  check(typeof month === "string" && /^(0[1-9]|1[0-2])\/\d{4}$/.test(month));
  const ids = new Set();
  for (const { briefing, reports } of turns) {
    const { actor, continuity } = briefing;
    check(briefing.month === month && Array.isArray(reports));
    check(Number.isInteger(actor.id) && actor.id >= 0 && actor.id <= 0xffffffff && !ids.has(actor.id));
    check(Number.isFinite(actor.cash) && Number.isFinite(actor.fans));
    check(!continuity || continuity.actorId === actor.id);
    ids.add(actor.id);
  }
  // A full-market report can be large. Keep only the display text and the
  // identity and action fields needed for pairing and later observations.
  const summary = turns.map(turn => ({
    briefing: { actor: turn.briefing.actor }, order: turn.order && { kind: turn.order.kind },
    facts: metrics(turn), proposal: proposal(turn),
  }));
  meetings.push({ meetingId, model, source, turns: summary, month });
}

// Targets are temporary IDs. Resolve names only in this executive's own reports.
const actions = {
  buy_private: ["shares", "list_investments"],
  hold: [], cut: ["bp"], buy: ["shares", "list_investments"], sell: ["shares", "list_investments"],
  accept: [null, "list_investments"], decline: [null, "list_investments"], withdraw: [null, "list_investments"],
  counter: ["dollars", "list_investments"], develop: [null, "research_markets", "opportunities"],
  reprice: ["cents", "inspect_portfolio", "releases"], release: [null, "inspect_operations", "launches"],
  delay: ["months", "inspect_operations", "launches"], promote: ["dollars", "inspect_operations", "campaigns"],
  research: [null, "inspect_operations", "research"], appoint: [null, "inspect_operations", "candidates"],
};

function proposal({ briefing, order, reports, issue }) {
  if (order === null) return "No proposal (" + (issue === undefined ? "executive error" : issueText(issue)) + ")";
  const { kind, target, amount, note } = order;
  check(typeof kind === "string" && Object.hasOwn(actions, kind));
  validateRecordedOrder(briefing, reports, order);
  const [unit, report, section] = actions[kind];
  check(Number.isSafeInteger(target) && (report ? target > 0 : target === 0));
  check(Number.isSafeInteger(amount) && (unit ? amount >= 0 : amount === 0));
  let action = kind;
  if (report) {
    const data = reports.find(r => r.name === report)?.data;
    const rows = section ? data?.[section] : data;
    const row = rows.find(r => r.id === target);
    check((kind === "buy" ? row.buyer : row.actorId) === briefing.actor.id);
    const label = row?.issuer ?? row?.name ?? row?.spec ?? row?.category;
    action += ` #${target}` + (label ? ` ${quote(label)}` : "");
    if (report === "list_investments" && (row.side === "incoming" || row.side === "sent")) {
      action += ` (ticket ${row.ticket}, ${row.shares} shares for ${row.total} dollars, due ${row.deadline})`;
    }
  }
  if (unit) action += ` ${amount} ${unit}`;
  const plan = ["strategy", "checkpoint", "lessons"].map(key => {
    const value = order[key];
    check(typeof value === "string");
    const saved = briefing.continuity?.[key];
    if (key === "lessons" && !value && !saved) return "";
    return `\n    ${key}${value ? "" : " (retained)"}: ${quote(value || saved)}`;
  });
  return `Proposed ${action}: ${quote(note)}${plan.join("")}`;
}

const delta = new Intl.NumberFormat("en-US", { signDisplay: "exceptZero", maximumFractionDigits: 2 });
const monthIndex = month => Number(month.slice(3)) * 12 + Number(month.slice(0, 2));

function metrics({ briefing: { actor, counts, tradeNews = [] }, reports, calls, callMs, interruptedCallMs }) {
  const facts = [`cash ${actor.cash}`, `fans ${actor.fans}`];
  if (calls !== undefined) {
    check(Number.isSafeInteger(calls) && calls > 0);
    facts.push(calls === 1 ? "1 call" : calls + " calls");
  }
  if (callMs !== undefined || interruptedCallMs !== undefined) {
    const valid = ms => Number.isSafeInteger(ms) && ms >= 0;
    const partial = interruptedCallMs !== undefined;
    check(Array.isArray(callMs) && callMs.every(valid) && (!partial || valid(interruptedCallMs)));
    check(callMs.length + Number(partial) === calls);
    if (callMs.length) facts.push(`call times ${callMs.join(", ")} ms`);
    if (partial) facts.push(`interrupted at ${interruptedCallMs} ms`);
  }
  if (Number.isFinite(actor.cut)) {
    facts.push(`cut ${actor.cut} bp`);
    const stores = reports.find(r => r.name === "inspect_stores")?.data.filter(s => s.owner === actor.name);
    if (stores?.length === 1 && Number.isFinite(stores[0].share)) facts.push(`share ${(stores[0].share * 100).toFixed(2)}%`);
  }
  if (Number.isInteger(counts?.projects)) facts.push(`projects ${counts.projects}`);
  if (Number.isInteger(counts?.releases)) facts.push(`releases ${counts.releases}`);
  const ledger = reports.find(r => r.name === "inspect_operations")?.data.ledger;
  const sales = ledger?.find(row => row.actorId === actor.id && row.category === "Sales");
  if (Number.isFinite(sales?.latest)) facts.push(`last closed sales ${sales.latest}`);
  check(Array.isArray(tradeNews));
  return facts.join(" · ") + tradeNews.map(item => `\n    Trade news: ${quote(item)}`).join("");
}

export function review(text) {
  const meetings = [];
  for (const line of text.replace(/\n$/, "").split("\n")) append(meetings, line);
  return render(meetings);
}

function render(meetings) {
  const { source, model } = meetings[0];
  const lines = [`${source === "game" ? "GAME" : "REHEARSAL (not game outcomes)"} · ${quote(model)}`,
    "Observed changes, not causal effects, profit or counterfactuals. Deltas are from the briefing unless noted."];
  for (const [i, meeting] of meetings.entries()) {
    lines.push(`\n${meeting.month} · ${meeting.meetingId}`);
    for (const turn of meeting.turns) {
      const { actor } = turn.briefing;
      const result = meeting.results?.get(actor.id);
      lines.push(`  #${actor.id} ${quote(actor.name)} / ${quote(actor.lead)} · ${turn.facts}`,
        `    ${turn.proposal}`,
        result ? `    ${result.status.toUpperCase()}: ${quote(result.detail)}` +
          (result.cash === null ? "" : ` · cash after batch ${result.cash}`) : "    UNCONFIRMED (no receipt)");
      const next = meetings[i + 1];
      if (!next || monthIndex(next.month) <= monthIndex(meeting.month) || result?.status === "skipped" ||
          (turn.order?.kind === "appoint" && result?.status === "applied")) continue;
      const later = next.turns.find(t => t.briefing.actor.id === actor.id)?.briefing.actor;
      if (!later || actor.name !== later.name || actor.lead !== later.lead) continue;
      const since = result ? `; ${delta.format(later.cash - result.cash)} since batch` : "";
      lines.push(`    → ${next.month} cash ${later.cash} (${delta.format(later.cash - actor.cash)}${since})` +
        ` · fans ${later.fans} (${delta.format(later.fans - actor.fans)})`);
    }
  }
  return lines.join("\n");
}

async function readJournal(file) {
  const meetings = [];
  const chunks = [];
  let length = 0;
  const decoder = new TextDecoder("utf-8", { fatal: true });
  function flush() {
    append(meetings, decoder.decode(Buffer.concat(chunks, length)));
    chunks.length = length = 0;
  }
  for await (const chunk of file.createReadStream({ autoClose: false })) {
    let start = 0;
    while (start < chunk.length) {
      const end = chunk.indexOf(10, start);
      const part = chunk.subarray(start, end < 0 ? chunk.length : end);
      length += part.length;
      check(length <= maxEventBytes);
      chunks.push(part);
      if (end < 0) break;
      flush();
      start = end + 1;
    }
  }
  if (length) flush();
  return render(meetings);
}

if (import.meta.main && process.argv.length !== 3) {
  console.error("Use node companion/replay.mjs FILE");
  process.exitCode = 2;
} else if (import.meta.main) {
  try {
    const file = await open(process.argv[2], constants.O_RDONLY | constants.O_NONBLOCK);
    try {
      const stat = await file.stat();
      check(stat.isFile() && stat.size > 0);
      console.log(await readJournal(file));
    } finally { await file.close(); }
  } catch {
    // Never echo a bad line, the path, or JSON.parse diagnostics to the terminal.
    console.error("Cannot read a valid journal. Check the file, meeting order and receipt roster.");
    process.exitCode = 1;
  }
}
