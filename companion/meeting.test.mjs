import assert from "node:assert/strict";
import test from "node:test";
import { convene, request } from "./meeting.mjs";

const session = "a".repeat(32);
const id = "b".repeat(32);
const encode = value => Buffer.from(value).toString("base64");
const decode = value => Buffer.from(value, "base64").toString();
const category = encode("Audio Tool / Default");
const product = encode("Écho\tPro\n2");
const actor = n => ["actor", n, encode(`Company ${n}`), encode(`CEO ${n}`), "", 0.6, 0.9, 50000, 800, -1, ""];
const release = ["release", 1, 21, category, product, 101, 202, 20.25, 1620, 2430, 0];

function meeting(...records) {
  const rows = [["month", "03/1990"], actor(1), ...records].map(row => row.join("\t")).join("\n") + "\n";
  return request(`[IntrigueRequest]\r\n${session}:${id}:${encode(rows)}\r\n`, session);
}

function call(name, args = {}) {
  return { type: "toolCall", id: name, name, arguments: args };
}

function reply(...content) {
  return { role: "assistant", stopReason: "toolUse", content };
}

test("decodes and scopes the product reports and treasuries for simultaneous independent turns", async () => {
  const batch = meeting(
    ["financial", 1, -104.25, 2], release,
    ["project", 1, category, encode("Studio"), encode("09/1990")],
    ["market", 1, category, 17.5, 800, encode("Tern"), encode("Mix"), 300, 14.95],
    ["opportunity", 1, 22, category, product],
    actor(2), ["financial", 2, 0, 0],
    ["release", 2, 0, category, encode("Stream"), 50, 900, 2.5, 0, 0, 1],
    ["project", 2, category, encode("Broadcast"), encode("queued")],
    ["opportunity", 2, 23, category, ""], ["opportunity", 2, 24, category, encode("Stream")],
  );
  assert.equal(batch.id, id);
  const briefings = new Map();
  const reports = new Map();
  const result = await convene(batch.snapshot, async ({ messages }) => {
    const briefing = JSON.parse(messages[0].content);
    const actorId = briefing.actor.id;
    if (messages.length === 1) {
      briefings.set(actorId, briefing);
      return reply(call("inspect_portfolio"), call("research_markets"));
    }
    const [portfolio, research] = messages.slice(2).map(message => JSON.parse(message.content[0].text));
    reports.set(actorId, { portfolio, research });
    if (actorId === 1) return reply(call("reprice", { target: portfolio.releases[0].id, amount: 1805, note: "Check demand." }));
    return reply(call("develop", { target: research.opportunities[0].id, note: "Build a new IP." }));
  });
  assert.equal(result.failed, false);
  assert.equal(decode(result.payload), `1\treprice\t21\t1805\t${encode("Check demand.")}\n2\tdevelop\t23\t0\t${encode("Build a new IP.")}`);
  assert.deepEqual(briefings.get(1), {
    actor: batch.snapshot.actors[0], month: "03/1990", financial: { actorId: 1, delta: -104.25, months: 2 },
    counts: { projects: 1, releases: 1, opportunities: 1 },
  });
  assert.deepEqual(briefings.get(2), {
    actor: batch.snapshot.actors[1], month: "03/1990", financial: { actorId: 2, delta: 0, months: 0 },
    counts: { projects: 1, releases: 1, opportunities: 2 },
  });
  const own = { actorId: 1, category: decode(category) };
  assert.deepEqual(reports.get(1), {
    portfolio: {
      releases: [{ ...own, id: 21, name: decode(product), users: 101, lifetimeUnits: 202, price: 20.25,
        minimum: 1620, maximum: 2430, subscription: false }],
      projects: [{ ...own, name: "Studio", status: "09/1990" }],
    },
    research: {
      markets: [{ ...own, recognition: 17.5, totalUsers: 800, leader: "Tern", topProduct: "Mix", topUsers: 300, topPrice: 14.95 }],
      opportunities: [{ ...own, id: 22, predecessor: decode(product) }],
    },
  });
  const other = { actorId: 2, category: decode(category) };
  assert.deepEqual(reports.get(2), {
    portfolio: {
      releases: [{ ...other, id: 0, name: "Stream", users: 50, lifetimeUnits: 900, price: 2.5,
        minimum: 0, maximum: 0, subscription: true }],
      projects: [{ ...other, name: "Broadcast", status: "queued" }],
    },
    research: { markets: [], opportunities: [{ ...other, id: 23, predecessor: "" }, { ...other, id: 24, predecessor: "Stream" }] },
  });
});

const operations = [
  ["ledger", 1, encode("Stock"), -135.75, 4.5, 2],
  ["launch", 1, 21, product, encode("08/1990"), 4.125, 5, 1, 2],
  ["campaign", 1, 22, product, 0.375, 700],
  ["research", 1, 0, category, 1989, encode("04/1990"), 1, 1234.5],
  ["staff", 1, 46, 3456.75, 0.75],
  ["candidate", 1, 23, 38, 0.75, 4567.25, 8000],
];

test("joins the six operations sections per actor and encodes exact operating orders", async () => {
  const { snapshot } = meeting(...operations, ["research", 1, 24, category, 1990, encode("01/1991"), 0, "1.2E+03"],
    actor(2), ["ledger", 2, encode("Loans"), 1000, 0, 1], ["launch", 2, 21, encode("Mix"), encode("12/1990"), 7, 9, 0, 3]);
  const reports = new Map();
  const result = await convene(snapshot, async ({ messages }) => {
    const { actor } = JSON.parse(messages[0].content);
    if (messages.length === 1) return reply(call("inspect_operations"));
    reports.set(actor.id, JSON.parse(messages.at(-1).content[0].text));
    return actor.id === 1 ? reply(call("appoint", { target: 23, note: "Pass the torch." }))
      : reply(call("delay", { target: 21, amount: 3, note: "Keep working." }));
  });
  assert.equal(result.failed, false);
  assert.equal(decode(result.payload), `1\tappoint\t23\t0\t${encode("Pass the torch.")}\n2\tdelay\t21\t3\t${encode("Keep working.")}`);
  assert.deepEqual(reports.get(1), {
    ledger: [{ actorId: 1, category: "Stock", latest: -135.75, prior: 4.5, periods: 2 }],
    launches: [{ actorId: 1, id: 21, name: decode(product), due: "08/1990", remainingWork: 4.125,
      scheduledMonths: 5, canRelease: true, maxDelay: 2 }],
    campaigns: [{ actorId: 1, id: 22, name: decode(product), awareness: 0.375, maxBudget: 700 }],
    research: [
      { actorId: 1, id: 0, spec: decode(category), year: 1989, eta: "04/1990", patent: true, monthlyWages: 1234.5 },
      { actorId: 1, id: 24, spec: decode(category), year: 1990, eta: "01/1991", patent: false, monthlyWages: 1200 },
    ],
    staff: [{ actorId: 1, age: 46, monthlySalary: 3456.75, focus: 0.75 }],
    candidates: [{ actorId: 1, id: 23, age: 38, creativity: 0.75, monthlySalary: 4567.25, hiringCost: 8000 }],
  });
  assert.deepEqual(reports.get(2), {
    ledger: [{ actorId: 2, category: "Loans", latest: 1000, prior: 0, periods: 1 }],
    launches: [{ actorId: 2, id: 21, name: "Mix", due: "12/1990", remainingWork: 7,
      scheduledMonths: 9, canRelease: false, maxDelay: 3 }],
    campaigns: [], research: [], staff: [], candidates: [],
  });
});

test("a malformed operating order fails only its own turn without forwarding provider data", async () => {
  const { snapshot } = meeting(...operations, actor(2));
  const result = await convene(snapshot, async ({ messages }) => {
    if (JSON.parse(messages[0].content).actor.id === 2) return reply(call("hold", { note: "Wait." }));
    if (messages.length === 1) return reply(call("inspect_operations"));
    return reply(call("promote", { target: 22, amount: 701, note: "Private diagnostic" }));
  });
  assert.equal(result.failed, true);
  assert.equal(decode(result.payload), `1\terror\t0\t0\t${encode("No valid decision returned.")}\n2\thold\t0\t0\t${encode("Wait.")}`);
});

test("rejects malformed, unowned and duplicate lead records in operating reports", () => {
  for (const row of operations) {
    assert.throws(() => meeting(row.slice(0, -1)), /Invalid/);
    assert.throws(() => meeting(row.with(1, 2)), /Invalid market actor/);
  }
  const [ledger, launch, campaign, research, staff, candidate] = operations;
  for (const row of [
    ledger.with(2, "!"), ledger.with(3, Infinity), ledger.with(4, " "), ledger.with(5, 0), ledger.with(5, 3),
    launch.with(2, 0), launch.with(4, encode("13/1990")), launch.with(5, "NaN"), launch.with(6, 1.5),
    launch.with(7, 2), launch.with(8, -1), launch.with(8, 4), campaign.with(4, Infinity), campaign.with(5, 20.5),
    research.with(2, -1), research.with(4, 1990.5), research.with(5, encode("00/1990")), research.with(6, "true"),
    research.with(7, 0), research.with(7, -1), research.with(7, Infinity), staff.with(4, "NaN"),
    candidate.with(2, 0), candidate.with(4, ""), candidate.with(6, "1,500"),
  ]) assert.throws(() => meeting(row), /Invalid/);
  assert.throws(() => meeting(staff, staff), /Duplicate/);
});

test("rejects malformed or unowned product and financial records", () => {
  for (const row of [
    ["market", 1, category, "NaN", 1, "", "", 0, 0], ["project", 2, category, product, encode("queued")],
    ["opportunity", 1, 0, category, ""], ["opportunity", 1, 1.5, category, ""],
    release.slice(0, -1), release.with(8, 24.3), release.with(10, 2),
    ["financial", 1, Infinity, 1], ["financial", 1, 500, -1],
  ]) assert.throws(() => meeting(row), /Invalid/);
  assert.throws(() => meeting(["financial", 1, 50, 1], ["financial", 1, 0, 0]), /Duplicate/);
});
