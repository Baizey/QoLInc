import assert from "node:assert/strict";
import { mkdir, mkdtemp, readFile, rename, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";
import test from "node:test";
import { FailedTurns, runMailbox } from "./mailbox.mjs";
import { review } from "./replay.mjs";
import { convene, request } from "./meeting.mjs";

const b64 = s => Buffer.from(s).toString("base64");
const id = "a".repeat(32);
const session = "b".repeat(32);
const ini = body => "[Other]\nnot-for-export\n[IntrigueRequest]\n" + body + "\n";
const briefing = b64("month\t01/1990\nactor\t2\t" + b64("Firm") + "\t" + b64("Lead") + "\t\t0.5\t0.7\t30000\t10\t-1\t\n");
const hold = { note: "Funds earmarked for launch.", strategy: "Grow in audio", checkpoint: "Review in June", lessons: "" };
const answer = (name, args) => ({ role: "assistant", stopReason: "toolUse", content: [
  { type: "thinking", thinking: "never serialize", thinkingSignature: "private signature" },
  { type: "text", text: "not a board minute" },
  { type: "toolCall", id: name, name, arguments: args },
] });

test("journal candidate includes only the scoped briefing, validated reports and accepted order", async () => {
  const { snapshot } = request(ini([session, id, briefing].join(":")), session);
  const complete = async ({ messages }) => messages.length === 1 ? answer("inspect_stores", {}) : answer("hold", hold);
  assert.equal((await convene(snapshot, complete)).turns, undefined);
  const { turns } = await convene(snapshot, complete, undefined, true);
  assert.equal(turns[0].order.note, hold.note);
  assert.deepEqual(turns[0].reports, [{ name: "inspect_stores", data: [] }]);
  assert.doesNotMatch(JSON.stringify(turns), /never serialize|private signature|not a board minute|not-for-export|thinking/);
  const bad = await convene(snapshot, async () => { throw new Error("provider diagnostics"); }, undefined, true);
  assert.equal(bad.turns[0].order, null);
  assert.doesNotMatch(JSON.stringify(bad), /provider diagnostics/);
});

test("a receipt is not a request, rejects malformed outcomes and omits skipped-company balances", () => {
  const decode = rows => request(ini([session, id, "receipt", "last", b64(rows)].join(":")), session);
  const ok = "2\tapplied\t" + b64("Queued Echo II") + "\t127.5\n";
  const skipped = "3\tskipped\t" + b64("Leadership changed") + "\t\n";
  assert.deepEqual(decode(ok + skipped), { receiptFor: id, last: true, results: [
    { actorId: 2, status: "applied", detail: "Queued Echo II", cash: 127.5 },
    { actorId: 3, status: "skipped", detail: "Leadership changed", cash: null },
  ] });
  for (const bad of [ok + ok, ok.trimEnd(), ok.replace("127.5", "NaN"), ok.replace("applied", "pending"),
    skipped.replace("\t\n", "\t11\n"), ok.replace("127.5", "")]) assert.throws(() => decode(bad));
});

// Filesystem transport only: exercise the exact production worker, never OAuth.
async function fixture(t) {
  const game = await mkdtemp(join(tmpdir(), "qolinc-mailbox-"));
  t.after(() => rm(game, { recursive: true, force: true }));
  const mods = join(game, "DLLMods");
  const folder = join(mods, "QoLInc");
  const xml = join(folder, "Intrigue.xml");
  const settings = join(mods, "QoLIncSetting.txt");
  const signal = AbortSignal.timeout(6000);
  const options = { game, rounds: 1, signal, record: join(game, "run.jsonl"), model: "scripted-test", source: "rehearsal" };
  await mkdir(folder, { recursive: true });
  await writeFile(join(folder, "CorporateIntrigue.cs"), "");
  async function send(line) {
    await writeFile(settings + ".tmp", ini(line));
    await rename(settings + ".tmp", settings);
  }
  await send("idle");
  async function wait(tag) {
    while (true) {
      const content = await readFile(xml, "utf8").catch(() => "");
      if (content.includes(":" + tag)) return content.slice("<Intrigue>".length, -"</Intrigue>".length).split(":")[0];
      await sleep(20, null, { signal });
    }
  }
  return { options, wait, send, xml };
}

test("stop during deliberation prevents a second call and recording; another companion cannot take the slot", async t => {
  const { options, wait, send, xml } = await fixture(t);
  let calls = 0;
  const worker = runMailbox({ ...options, connect: async () => async () => {
    calls++;
    await send("idle");
    return answer("inspect_stores", {});
  } });
  const key = await wait("record");
  await assert.rejects(runMailbox({ ...options, record: undefined, connect: async () => assert.fail() }), { code: "EEXIST" });
  await send([key, id, briefing].join(":"));
  await worker;
  assert.equal(calls, 1);
  assert.equal(await readFile(options.record, "utf8"), "");
  await assert.rejects(readFile(xml), { code: "ENOENT" });
});

for (const [label, meeting, status] of [["wrong meeting", session, "held"], ["wrong outcome", id, "applied"]])
test(label + " leaves only the proposal, never a false confirmation", async t => {
  const { options, wait, send } = await fixture(t);
  const worker = runMailbox({ ...options, connect: async () => async () => answer("hold", hold) });
  const key = await wait("record");
  await send([key, id, briefing].join(":"));
  await wait(id + ":last:");
  await send([key, meeting, "receipt", "last", b64("2\t" + status + "\t" + b64("Held") + "\t42\n")].join(":"));
  await assert.rejects(worker, /Unmatched meeting receipt/);
  const log = await readFile(options.record, "utf8");
  assert.equal(JSON.parse(log).event, "proposals");
  assert(!log.includes(key));
});

test("failed turns retain the receipt and fail the run without another meeting", async t => {
  const { options, wait, send } = await fixture(t);
  const output = [];
  t.mock.method(console, "error", message => output.push(message));
  t.mock.method(console, "log", message => output.push(message));
  const worker = runMailbox({ ...options, rounds: 2, connect: async () => async ({ messages }) => {
    if (JSON.parse(messages[0].content).actor.id === 2) throw new Error("secret");
    return answer("hold", hold);
  } });
  const key = await wait("record");
  const data = Buffer.from(briefing, "base64").toString();
  const second = data.slice(data.indexOf("actor")).replace("actor\t2", "actor\t3");
  await send([key, id, b64(data + second)].join(":"));
  await wait(id + ":last:");
  const rows = "2\terror\t" + b64("Unavailable") + "\t42\n3\theld\t" + b64("Held") + "\t60\n";
  await send([key, id, "receipt", "last", b64(rows)].join(":"));
  await assert.rejects(worker, FailedTurns);
  assert(output.includes('#2 "Firm" · Provider request failed'));
  assert(output.includes("Receipt · 1 error · 1 held"));
  assert.doesNotMatch(output.join(""), /secret/);
  const log = await readFile(options.record, "utf8");
  assert(!log.includes("secret"));
  assert.match(review(log), /No proposal .Provider request failed/);
  assert.equal(JSON.parse(log.trim().split("\n")[1]).results[0].status, "error");
});
