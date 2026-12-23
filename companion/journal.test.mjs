import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { mkdtemp, readFile, rm, stat, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";
import { openJournal } from "./journal.mjs";
import { review as render } from "./replay.mjs";

const first = "a".repeat(32);
const second = "b".repeat(32);
const model = "scripted-test";

async function scratch(t) {
  const dir = await mkdtemp(join(tmpdir(), "journal-"));
  t.after(() => rm(dir, { recursive: true, force: true }));
  return join(dir, "meetings.jsonl");
}

function turn(id, month = "12/1990", lead = "Ari") {
  return {
    briefing: {
      month, actor: { id, name: `Firm ${id}`, lead, cash: 1000, fans: 30, cut: 1500, traits: [], memory: "" },
      financial: null, continuity: { actorId: id, strategy: "Win audio.", checkpoint: "Check sales.", lessons: "", actions: [] },
      projects: [], research: [], holdings: [], counts: { projects: 0, releases: 1, opportunities: 0 },
    },
    reports: [{ name: "list_investments", data: [{ id: 7, buyer: id, issuer: `Issuer ${id}`, maxShares: 25 }] }],
    order: { kind: "buy", target: 7, amount: 10, note: "Build a stake.", strategy: "", checkpoint: "Check dividends.", lessons: "" },
  };
}

const result = (actorId, status = "applied", cash = 900) => ({ actorId, status, cash, detail: `Outcome ${actorId}` });

function replay(path, expected = 0) {
  const cli = fileURLToPath(new URL("./replay.mjs", import.meta.url));
  const { status, stdout, stderr } = spawnSync(process.execPath, [cli, path], { encoding: "utf8" });
  assert.equal(status, expected, stderr);
  if (expected) assert.equal(stdout, "");
  else assert.equal(stderr, "");
  return stdout || stderr;
}

test("exclusive private JSONL records only game fields, with a durable proposals-only state", async t => {
  const path = await scratch(t);
  const log = await openJournal(path, model, "game");
  const dirty = turn(1);
  dirty.messages = [{ thinking: "private" }];
  dirty.briefing.session = dirty.briefing.actor.oauth = dirty.reports[0].data[0].token = "private";
  dirty.reports[0].toolCallId = dirty.order.errorMessage = "private";
  try {
    await log.proposals(first, [dirty]);
    if (process.platform !== "win32") assert.equal((await stat(path)).mode & 0o777, 0o600);
    assert.match(replay(path), /UNCONFIRMED/);
    await log.receipt(first, [{ ...result(1), credentials: "private" }]);
  } finally { await log.close(); }
  await assert.rejects(openJournal(path, model, "game"), { code: "EEXIST" });
  const lines = (await readFile(path, "utf8")).split("\n");
  assert.equal(lines.pop(), "");
  assert.deepEqual(lines.map(line => JSON.parse(line)), [
    { event: "proposals", meetingId: first, source: "game", model, turns: [turn(1)] },
    { event: "receipt", meetingId: first, results: [result(1)] },
  ]);
});

test("game journals preserve scoped equity evidence and escaped trade news, and recheck counters", async t => {
  const path = await scratch(t);
  const item = turn(1);
  item.briefing.tradeNews = ["Offer expired\n\x1bAPPLIED", "Settled"];
  const row = { actorId: 1, id: 8, side: "incoming", issuer: "Reed", holder: "A", buyerName: "B", price: 25.25,
    maxShares: 10, totalShares: 1000, fans: 30, owned: 0.02, ticket: 90, shares: 8, total: 202, maxTotal: 250, deadline: "02/1991" };
  item.reports[0].data.push({ ...row, private: "discard" });
  Object.assign(item.order, { kind: "counter", target: 8, amount: 240 });
  const log = await openJournal(path, model, "game");
  try { await log.proposals(first, [item]); } finally { await log.close(); }
  const raw = await readFile(path, "utf8");
  const event = JSON.parse(raw);
  const [recorded] = event.turns;
  assert.deepEqual(recorded.briefing.tradeNews, item.briefing.tradeNews);
  const evidence = recorded.reports[0].data[1];
  assert.deepEqual(evidence, row);
  const review = render(raw);
  assert.match(review, /Trade news: "Settled"/);
  assert.doesNotMatch(review, /\x1b|\nAPPLIED/);
  assert.match(review, /counter #8 "Reed" \(ticket 90, 8 shares for 202 dollars, due 02\/1991\) 240 dollars/);
  for (const bad of [{ actorId: 2 }, { side: "sent" }, { total: 240 }, { maxTotal: 239 }, { ticket: 0 }]) {
    Object.assign(evidence, row, bad);
    assert.throws(() => render(JSON.stringify(event)));
  }
});

test("streamed replay handles a large multi-chunk event and rejects invalid UTF-8", async t => {
  const path = await scratch(t);
  const item = turn(1);
  item.reports[0].data[0].holder = "東".repeat(50000);
  const log = await openJournal(path, model, "game");
  try {
    await log.proposals(first, [item]);
    await log.receipt(first, [result(1)]);
  } finally { await log.close(); }
  assert.match(replay(path), /APPLIED/);
  const data = await readFile(path);
  data[data.indexOf("東")] = 0xff;
  await writeFile(path, data);
  assert.match(replay(path, 1), /valid journal/);
});

test("pairs receipts and later observations by actor, not array order or temporary target", async t => {
  const path = await scratch(t);
  const log = await openJournal(path, model, "rehearsal");
  const later = turn(1, "01/1991");
  later.calls = 4;
  Object.assign(later.briefing.actor, { cash: 1123.5, fans: 24 });
  later.reports.push({ name: "inspect_stores", data: [{ owner: "Firm 1", share: 0.42 }] },
    { name: "inspect_operations", data: { launches: [], campaigns: [], research: [], candidates: [], staff: [],
      ledger: [{ actorId: 1, category: "Sales", latest: 210 }] } });
  Object.assign(later.order, { kind: "hold", target: 0, amount: 0, checkpoint: "" });
  const failed = turn(2, "01/1991");
  failed.order = null;
  failed.calls = 1;
  try {
    await log.proposals(first, [turn(1), turn(2)]);
    await log.receipt(first, [result(2, "rejected", 1000), result(1)]);
    await log.proposals(second, [failed, later]);
    await log.receipt(second, [result(1, "held", 1123.5), result(2, "error", 1000)]);
  } finally { await log.close(); }
  const review = replay(path);
  assert.match(review, /REHEARSAL.*scripted-test/);
  assert.match(review, /not causal/);
  assert.match(review, /buy #7 "Issuer 1" 10 shares: "Build a stake\."/);
  assert.match(review, /strategy \(retained\): "Win audio\."/);
  assert.match(review, /checkpoint \(retained\): "Check sales\."/);
  assert.match(review, /APPLIED: "Outcome 1" · cash after batch 900\n +→ 01\/1991 cash 1123.5 \(\+123.5; \+223.5 since batch\) · fans 24 \(-6\)/);
  assert.match(review, /4 calls · cut 1500 bp · share 42.00%.*last closed sales 210/);
  assert.match(review, /1 call · cut 1500 bp/);
  assert.match(review, /REJECTED: "Outcome 2"/);
  assert.match(review, /No proposal .*\n +ERROR: "Outcome 2"/);
  assert.match(review, /HELD: "Outcome 1"/);
});

test("no comparison across replacement leads or skipped identities, no skipped cash or terminal escapes", async t => {
  const path = await scratch(t);
  const log = await openJournal(path, model, "game");
  const dirty = turn(1);
  dirty.briefing.actor.name = "\x1b[31m\nAPPLIED\r\u202e";
  try {
    await log.proposals(first, [dirty, turn(2)]);
    await log.receipt(first, [{ ...result(1), detail: "\x9b\u2028\u2029" }, result(2, "skipped", 987654)]);
    await log.proposals(second, [turn(1, "01/1991", "Sam"), turn(2, "01/1991")]);
  } finally { await log.close(); }
  const raw = await readFile(path, "utf8");
  assert.doesNotMatch(raw, /987654/);
  assert.equal(JSON.parse(raw.split("\n")[1]).results[1].cash, null);
  const review = replay(path);
  assert.doesNotMatch(review, /→|[\x1b\x9b\r\u2028\u2029\u202e]|\nAPPLIED/);
  assert.match(review, /SKIPPED: "Outcome 2"\n/);
  assert.equal(review.match(/UNCONFIRMED/g).length, 2);
});

test("replay distinguishes completed call durations from interrupted time and rejects inconsistent samples", () => {
  const timed = fields => render(JSON.stringify({ event: "proposals", meetingId: first, source: "game", model,
    turns: [{ ...turn(1), order: null, calls: 2, ...fields }] }));
  assert.match(timed({ callMs: [12], interruptedCallMs: 42 }), /call times 12 ms · interrupted at 42 ms/);
  assert.match(timed({ callMs: [0, 900] }), /call times 0, 900 ms/);
  for (const invalid of [{ callMs: [2] }, { callMs: [1, -3] }, { callMs: [0], interruptedCallMs: "12" },
    { interruptedCallMs: 2 }, { callMs: [1, 2], interruptedCallMs: 4 }]) assert.throws(() => timed(invalid));
});

test("replay rechecks the offer, actor, amount and report before showing success", () => {
  for (const corrupt of [
    t => { t.order.amount = 26; }, t => { t.reports = []; }, t => { t.reports[0].data[0].buyer = 2; },
    t => t.reports[0].data.push(t.reports[0].data[0]), t => t.reports.push(t.reports[0]),
    t => Object.assign(t.order, { kind: "promote", amount: 0 }),
    t => Object.assign(t.order, { kind: "cut", target: 0, amount: 2600 }),
  ]) {
    const item = turn(1);
    corrupt(item);
    const events = [
      { version: 1, event: "proposals", meetingId: first, source: "game", model, turns: [item] },
      { version: 1, event: "receipt", meetingId: first, results: [result(1)] },
    ];
    assert.throws(() => render(events.map(e => JSON.stringify(e)).join("\n")));
  }
});

test("rejects malformed, stale, duplicate or unpaired receipts before printing any success", async t => {
  const path = await scratch(t);
  const batch = { version: 1, event: "proposals", meetingId: first, source: "game", model, turns: [turn(1), turn(2)] };
  const receipt = { version: 1, event: "receipt", meetingId: first, results: [result(1), result(2)] };
  const next = { ...batch, meetingId: second };
  for (const events of [
    [receipt], [batch, receipt, receipt], [batch, next, receipt], [batch, receipt, batch],
    [batch, receipt, { ...next, source: "rehearsal" }], [batch, receipt, { ...next, model: "other" }],
    [{ ...batch, turns: [turn(1), { ...turn(2), order: null }] }, receipt],
    [{ ...batch, turns: [turn(1), turn(1)] }, receipt],
    [batch, { ...receipt, results: [result(1)] }], [batch, { ...receipt, meetingId: second }],
    ...[result(1), result(3), result(2, "unknown"), result(2, "held"), result(2, "skipped"), result(2, "applied", null),
      { ...result(2), detail: 10 }].map(bad => [batch, { ...receipt, results: [result(1), bad] }]),
  ]) {
    assert.throws(() => render(events.map(e => JSON.stringify(e)).join("\n")), /Invalid journal|Unmatched meeting receipt/);
  }
  await writeFile(path, JSON.stringify(batch) + "\n\x1b[31mprivate broken JSON");
  assert.doesNotMatch(replay(path, 1), /private|\x1b/);
});
