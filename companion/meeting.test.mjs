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

test("rejects malformed or unowned product and financial records", () => {
  for (const row of [
    ["market", 1, category, "NaN", 1, "", "", 0, 0], ["project", 2, category, product, encode("queued")],
    ["opportunity", 1, 0, category, ""], ["opportunity", 1, 1.5, category, ""],
    release.slice(0, -1), release.with(8, 24.3), release.with(10, 2),
    ["financial", 1, Infinity, 1], ["financial", 1, 500, -1],
  ]) assert.throws(() => meeting(row), /Invalid/);
  assert.throws(() => meeting(["financial", 1, 50, 1], ["financial", 1, 0, 0]), /Duplicate/);
});
