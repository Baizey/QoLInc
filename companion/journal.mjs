import { open } from "node:fs/promises";
import { issueText } from "./failures.mjs";

export function quote(value) {
  if (typeof value !== "string") throw new Error("Invalid journal");
  return JSON.stringify(value).replace(/[\p{Cc}\p{Cf}\u2028\u2029]/gu, c => `\\u{${c.codePointAt(0).toString(16)}}`);
}

export const maxEventBytes = 64 * 1024 * 1024;

// Record only gameplay fields, never a provider response or the mailbox envelope.
const projects = "actorId category name status";
const research = "actorId id spec year eta patent monthlyWages";
const reportFields = {
  inspect_stores: "owner name share cut",
  list_investments: "id buyer actorId side issuer holder buyerName price maxShares totalShares fans owned ticket shares total maxTotal deadline",
  inspect_portfolio: { releases: "actorId id category name users lifetimeUnits price minimum maximum subscription", projects },
  research_markets: {
    markets: "actorId category recognition totalUsers leader topProduct topUsers topPrice",
    opportunities: "actorId id category predecessor",
  },
  inspect_operations: {
    ledger: "actorId category latest prior periods", launches: "actorId id name due remainingWork scheduledMonths canRelease maxDelay",
    campaigns: "actorId id name awareness maxBudget", research, staff: "actorId age monthlySalary focus",
    candidates: "actorId id age creativity monthlySalary hiringCost",
  },
};

function fields(row, names) {
  if (row == null) return row;
  return Object.fromEntries(names.split(" ").map(key => {
    const value = row[key];
    if (value !== null && typeof value === "object" &&
        !(["traits", "actions"].includes(key) && Array.isArray(value) && value.every(item => typeof item === "string"))) {
      throw new Error("Unexpected nested gameplay data");
    }
    return [key, value];
  }));
}

function rows(data, names) {
  return data?.map(row => fields(row, names));
}

function report({ name, data }) {
  if (typeof name !== "string" || !Object.hasOwn(reportFields, name)) throw new Error("Unknown gameplay report");
  const schema = reportFields[name];
  if (typeof schema === "string") return { name, data: rows(data, schema) };
  return { name, data: Object.fromEntries(Object.entries(schema).map(([key, names]) => [key, rows(data[key], names)])) };
}

function turn({ briefing: b, reports, order, calls, issue }) {
  if (order === null && issue !== undefined) issueText(issue);
  if (calls !== undefined && (!Number.isSafeInteger(calls) || calls < 1)) throw new Error("Invalid call count");
  if (b.tradeNews !== undefined && (!Array.isArray(b.tradeNews) || !b.tradeNews.every(item => typeof item === "string")))
    throw new Error("Invalid trade news");
  const briefing = {
    month: b.month, actor: fields(b.actor, "id name lead traits creativity savvy cash fans cut memory"), tradeNews: b.tradeNews,
    financial: fields(b.financial, "actorId delta months"),
    continuity: fields(b.continuity, "actorId strategy checkpoint lessons revised lastAttempt actions"),
    projects: rows(b.projects, projects), research: rows(b.research, research),
    holdings: rows(b.holdings, "actorId issuer stake price value"), counts: fields(b.counts, "projects releases opportunities"),
  };
  return { briefing, calls, issue: order === null ? issue : undefined, reports: reports.map(report),
    order: fields(order, "kind target amount note strategy checkpoint lessons") };
}

function result({ actorId, status, detail, cash }) {
  if (!Number.isInteger(actorId) || typeof status !== "string" || typeof detail !== "string" ||
      (status !== "skipped" && !Number.isFinite(cash))) throw new Error("Invalid journal result");
  return { actorId, status, detail, cash: status === "skipped" ? null : cash };
}

function requireMatch(ok) {
  if (!ok) throw new Error("Unmatched meeting receipt");
}

// Validate the full batch before showing any result. Only the immediately preceding
// proposals can receive a receipt, and row order need not match executive order.
export function pairReceipt(meeting, { meetingId, results }) {
  requireMatch(meeting?.meetingId === meetingId && !meeting.results && Array.isArray(results));
  requireMatch(results.length === meeting.turns.length);
  const paired = new Map();
  for (const result of results) {
    const { actorId, status, detail, cash } = result;
    const turn = meeting.turns.find(t => t.briefing.actor.id === actorId);
    requireMatch(turn && !paired.has(actorId) && typeof detail === "string");
    if (status === "skipped") requireMatch(cash === null);
    else {
      requireMatch(Number.isFinite(cash));
      requireMatch(turn.order === null ? status === "error" :
        turn.order.kind === "hold" ? status === "held" : status === "rejected" || status === "applied");
    }
    paired.set(actorId, result);
  }
  return paired;
}

export async function openJournal(path, model, source) {
  if (!["game", "rehearsal"].includes(source) || typeof model !== "string" || !model) throw new Error("Invalid journal source");
  const file = await open(path, "wx", 0o600);
  async function record(event, meetingId, data) {
    if (typeof meetingId !== "string" || !/^[a-f0-9]{32}$/.test(meetingId)) throw new Error("Invalid meeting ID");
    const line = JSON.stringify({ event, meetingId, ...data });
    if (Buffer.byteLength(line) > maxEventBytes) throw new Error("Oversized journal event");
    await file.writeFile(line + "\n");
    await file.sync();
  }
  return {
    async proposals(id, turns) {
      await record("proposals", id, { source, model, turns: turns.map(turn) });
    },
    async receipt(id, results) {
      await record("receipt", id, { results: results.map(result) });
    },
    async close() { await file.close(); },
  };
}
