import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { mkdir, mkdtemp, readFile, rename, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { createInterface } from "node:readline";
import { setTimeout as sleep } from "node:timers/promises";
import { parseArgs } from "node:util";
import { emergencyCallLimit } from "../companion/executive.mjs";
import { FailedTurns, runMailbox } from "../companion/mailbox.mjs";

// Only the Pi transport is scripted. Read real tool results, including the
// meeting-local IDs; the companion and council still validate every order.
async function scripted({ messages }) {
  const { month, actor } = JSON.parse(messages[0].content);
  const retailer = actor.id === 2;
  function call(name, args = {}) {
    return { type: "toolCall", id: name, name, arguments: args };
  }
  function reply(...content) { return { role: "assistant", stopReason: "toolUse", content }; }
  if (messages.length === 1) return retailer ? reply(call("inspect_stores")) :
    reply(call("inspect_portfolio"), call("inspect_operations"));

  const data = messages.filter(m => m.role === "toolResult").map(m => JSON.parse(m.content[0].text));
  function order(kind, note, args) {
    return reply(call(kind, { note, strategy: "", checkpoint: "", lessons: "", ...args }));
  }
  if (retailer) {
    const shop = data[0].find(store => store.owner === actor.name);
    if (month === "01/1990") return order("cut", "Undercut the larger store and watch share.", {
      amount: shop.cut - 100, strategy: "Win publishers with lower fees.", checkpoint: "Reach 45% share by June.",
    });
    if (month === "02/1990") return order("cut", "Try a deeper discount.", {
      amount: shop.cut - 100, strategy: "Prioritize volume over margins.", checkpoint: "Review in March.",
    });
    return order("hold", "Measure share at the current fee.");
  }
  const [{ releases }, { campaigns, research }] = data;
  const [echo] = releases;
  if (month === "01/1990") return order("hold", "Establish a baseline before changing price.", {
    strategy: "Grow Echo's audience with affordable audio tools.", checkpoint: "Review sales after a February price test.",
  });
  if (month === "02/1990") return order("reprice", "Test a $90 price point.", { target: echo.id, amount: 9000 });
  if (month === "03/1990") return order("promote", "Advertise the new price.", {
    target: campaigns.find(c => c.name === echo.name).id, amount: 14000, checkpoint: "Compare April sales and payroll.",
  });
  if (month === "04/1990") return order("research", "Invest in audio technology.", {
    target: research.find(r => r.spec === "Audio").id,
  });
  return order("hold", "Track sales while the lab works.");
}

async function verify(record, ids, model) {
  const events = (await readFile(record, "utf8")).trimEnd().split("\n").map(line => JSON.parse(line));
  assert.equal(events.length, 2 * ids.length);
  assert.equal(new Set(ids).size, ids.length);
  function byActor(rows, key) {
    const ordered = rows.toSorted((a, b) => key(a) - key(b));
    assert.deepEqual(ordered.map(key), [2, 3]);
    return ordered;
  }
  for (const [i, id] of ids.entries()) {
    const proposals = events[2 * i], receipt = events[2 * i + 1];
    assert.deepEqual([proposals.version, proposals.event, proposals.meetingId, proposals.source, proposals.model],
      [1, "proposals", id, "rehearsal", model]);
    assert.deepEqual([receipt.version, receipt.event, receipt.meetingId], [1, "receipt", id]);
    const [shop, studio] = byActor(proposals.turns, turn => turn.briefing.actor.id);
    const [fee, product] = byActor(receipt.results, result => result.actorId);
    assert.deepEqual([shop.order.kind, fee.status], i === 0 ? ["cut", "applied"] :
      i === 1 ? ["cut", "rejected"] : ["hold", "held"]);
    assert.equal(studio.order.kind, ["hold", "reprice", "promote", "research"][i] ?? "hold");
    assert.equal(product.status, studio.order.kind === "hold" ? "held" : "applied");
    assert.equal(product.cash, studio.briefing.actor.cash - (i === 2 ? 14000 : 0));
    assert.equal(fee.cash, shop.briefing.actor.cash);
    assert.equal(shop.briefing.actor.cut, [1500, 1400][i] ?? 1450);
    assert.equal(studio.reports[0].data.releases[0].price, i < 2 ? 100 : 90);
    if (i >= 2) {
      const sales = studio.reports[1].data.ledger.find(row => row.category === "Sales");
      assert.notEqual(sales.latest, sales.prior);
    }
    for (const { briefing, calls } of proposals.turns) {
      assert.equal(calls, 2);
      assert.equal(briefing.month, String(i + 1).padStart(2, "0") + "/1990");
      if (!i) assert.equal(briefing.continuity, null);
      else {
        const first = events[0].turns.find(t => t.briefing.actor.id === briefing.actor.id);
        assert.equal(briefing.continuity.strategy, first.order.strategy);
        assert.notEqual(briefing.financial.delta, 0);
      }
    }
    if (i === 2) {
      assert.match(shop.briefing.continuity.lastAttempt, /Rejected cut/);
      assert.equal(shop.briefing.continuity.actions.length, 1);
      assert.equal(shop.briefing.financial.months, 2);
    }
    if (i >= 4) assert.equal(studio.briefing.research[0].spec, "Audio");
  }
}

async function drive({ command, settings, xml, rounds, live, record, stop }) {
  const { signal } = stop;
  let timer;
  function deadline(ms) {
    clearTimeout(timer);
    timer = setTimeout(() => stop.abort(new Error("Rehearsal timed out")), ms);
  }
  async function poll(pattern) {
    while (true) {
      signal.throwIfAborted();
      let contents;
      try { contents = await readFile(xml, "utf8"); }
      catch (error) { if (error.code !== "ENOENT") throw error; }
      const message = /^<Intrigue>([^<]+)<\/Intrigue>$/.exec(contents)?.[1];
      if (message && pattern.test(message)) return message;
      await sleep(25, null, { signal });
    }
  }
  async function post(value) {
    await writeFile(settings + ".tmp", `[IntrigueRequest]\n${value}\n`);
    await rename(settings + ".tmp", settings);
  }

  const child = spawn(command[0], command.slice(1), {
    stdio: ["pipe", "pipe", "inherit"], signal, killSignal: "SIGKILL",
    env: { ...process.env, QOLINC_SCRIPTED: live ? "0" : "1" },
  });
  const closed = new Promise(resolve => child.once("close", resolve));
  child.on("error", error => stop.abort(error));
  child.on("exit", code => {
    if (code !== 0) stop.abort(new Error("Council runner failed"));
  });
  child.stdin.on("error", error => stop.abort(error));
  const lines = createInterface({ input: child.stdout })[Symbol.asyncIterator]();
  async function exchange(message) {
    deadline(10_000);
    child.stdin.write(message + "\n");
    const { value, done } = await lines.next();
    signal.throwIfAborted();
    if (done) throw new Error("Council runner closed before replying");
    return value;
  }

  const ids = [];
  try {
    deadline(live ? 300_000 : 10_000); // Allow time for explicit browser login.
    const greeting = await poll(new RegExp(`^[a-f0-9]{32}:${record ? "record" : "ready"}$`));
    const session = greeting.split(":")[0];
    while (ids.length < rounds) {
      // Do not overwrite an acknowledgement before the companion consumes it.
      if (ids.length) await poll(new RegExp(`^${greeting}$`));
      const request = await exchange(greeting);
      const [sender, id] = request.split(":");
      assert.equal(sender, session);
      assert.match(id, /^[a-f0-9]{32}$/);
      ids.push(id);
      await post(request);
      deadline(live ? 125_000 : 10_000);
      const reply = await poll(new RegExp(`^${session}:${id}:(more|last):[A-Za-z0-9+/]+=*$`));
      const receipt = await exchange(reply);
      if (record) assert.match(receipt, new RegExp(`^${session}:${id}:receipt:(more|last):[A-Za-z0-9+/]+=*$`));
      else assert.equal(receipt, "idle");
      await post(receipt);
      if (reply.includes(":last:") || receipt.includes(":last:")) break;
    }
    child.stdin.end();
    assert.equal(await closed, 0, "Council runner failed");
    return ids;
  } finally {
    clearTimeout(timer);
    if (child.exitCode === null && child.signalCode === null) child.kill("SIGKILL");
    await closed;
  }
}

const args = process.argv.slice(2), separator = args.lastIndexOf("--");
const { values } = parseArgs({ args: args.slice(0, separator), options: {
  rounds: { type: "string" }, record: { type: "string" }, "live-model": { type: "string" },
} });
const live = values["live-model"] !== undefined;
values.rounds ??= live ? "1" : "3";
if (separator < 0 || !args[separator + 1] || !/^(?:[1-9]|1[0-2])$/.test(values.rounds) ||
    values.record === "" || values["live-model"] === "") {
  console.error("Use [--rounds 1..12] [--record NEW_PATH] [--live-model ID] -- <council runner>");
  process.exit(2);
}
const rounds = Number(values.rounds);
const model = values["live-model"] ?? "scripted-test";
let connect = async () => scripted;
if (live) {
  const provider = await import("../companion/provider.mjs").catch(() => {
    console.error("Live rehearsal requires the ChatGPT provider. Run npm ci in companion/ first.");
    process.exit(1);
  });
  if (!provider.modelIds().includes(model)) {
    console.error("Unknown ChatGPT model ID. Choose from:", provider.modelIds().join(", "));
    process.exit(2);
  }
  connect = provider.connect;
}

const stop = new AbortController();
for (const name of ["SIGINT", "SIGTERM"]) process.once(name, () => {
  process.exitCode = name === "SIGINT" ? 130 : 143;
  stop.abort();
});
const game = await mkdtemp(join(tmpdir(), "qolinc-rehearsal-"));
try {
  const mods = join(game, "DLLMods"), mod = join(mods, "QoLInc");
  const settings = join(mods, "QoLIncSetting.txt"), xml = join(mod, "Intrigue.xml");
  await mkdir(mod, { recursive: true });
  await writeFile(join(mod, "CorporateIntrigue.cs"), "");
  await writeFile(settings, "[IntrigueRequest]\nidle\n");
  const record = values.record ? resolve(values.record) : live ? undefined : join(game, "test.jsonl");
  stop.signal.throwIfAborted();
  console.log(`Synthetic market · ${live ? "live ChatGPT: " + model : "scripted replies (offline)"} · month limit: ${rounds}`);
  if (live) console.log(`Sending synthetic data to OpenAI using your ChatGPT plan. Two executives aim for 3 calls each per month; emergency cutoff ${emergencyCallLimit} each (${2 * emergencyCallLimit * rounds} maximum total).`);
  const tasks = [
    runMailbox({ game, model, rounds, signal: stop.signal, connect, record, source: "rehearsal" }),
    drive({ command: args.slice(separator + 1), settings, xml, rounds, live, record, stop }),
  ];
  try {
    const [, ids] = await Promise.all(tasks);
    if (live) console.log(`Live rehearsal ended · synthetic meetings: ${ids.length}`);
    else {
      assert.equal(ids.length, rounds);
      await verify(record, ids, model);
      console.log(`Verified ${2 * rounds} scripted orders and council results${rounds >= 3 ? ", including stale rejection and plan continuity" : ""}.`);
    }
    if (values.record) console.log("Recording:", record);
  } finally {
    stop.abort();
    await Promise.allSettled(tasks);
  }
} catch (error) {
  if (!process.exitCode) {
    console.error(error instanceof FailedTurns ? error.message :
      error.code === "EEXIST" ? "Recording already exists; choose a new path." :
      live ? "Live rehearsal stopped. Check model access, login and file permissions." : error.cause?.message ?? error.message);
    process.exitCode = 1;
  }
} finally {
  await rm(game, { recursive: true, force: true });
}
