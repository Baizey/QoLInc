import { randomUUID } from "node:crypto";
import { readFile, rename, rm, stat, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";
import { parseArgs } from "node:util";
import { connect, modelIds } from "./provider.mjs";
import { convene, request } from "./meeting.mjs";

const { values } = parseArgs({ options: {
  models: { type: "boolean" }, model: { type: "string" }, game: { type: "string" },
  rounds: { type: "string", default: "1" },
} });
if (values.models) {
  console.log(modelIds().join("\n"));
  process.exit(0);
}
if (!values.game || !modelIds().includes(values.model) || !/^(?:[1-9]|1[0-2])$/.test(values.rounds)) {
  console.error('Use --models or --game "/path/to/Software Inc" --model <catalog ID> [--rounds 1..12]');
  process.exit(2);
}

const mods = join(values.game, "DLLMods");
const settings = join(mods, "QoLIncSetting.txt");
const reply = join(mods, "QoLInc", "Intrigue.xml");
const session = randomUUID().replaceAll("-", "");
const temp = reply + "." + session;
const stop = new AbortController();
const { signal } = stop;
for (const name of ["SIGINT", "SIGTERM"]) process.once(name, () => stop.abort());

function envelope(value) {
  return "<Intrigue>" + session + ":" + value + "</Intrigue>";
}

async function publish(value) {
  // Same-directory rename: Unity must never see a partially written XML node.
  await writeFile(temp, envelope(value), { flag: "wx", mode: 0o600 });
  await rename(temp, reply);
}

async function current() {
  return request(await readFile(settings, "utf8"), session);
}

async function run() {
  await stat(join(mods, "QoLInc", "CorporateIntrigue.cs"));
  await stat(settings);
  // Reserve the reply slot before login. A second companion must never replace it.
  await writeFile(reply, envelope("starting"), { flag: "wx", mode: 0o600 });
  let remaining = Number(values.rounds);
  console.log("ChatGPT plan · " + values.model + " · up to " + remaining + " monthly meetings, 6 executives, 3 calls each.");
  console.log("Selected company and market data go to OpenAI only after in-game confirmation.");
  const complete = await connect(values.model, signal);
  signal.throwIfAborted();
  await publish("ready");
  console.log("Ready. Market → Corporate Intrigue → select executives → Start Codex. Ctrl+C to stop.");
  const seen = new Set();
  while (remaining > 0) {
    await sleep(400, null, { signal });
    const meeting = await current();
    if (!meeting || seen.has(meeting.id)) continue;
    const { id, snapshot } = meeting;
    await publish("busy");
    seen.add(id);
    remaining--;
    console.log(snapshot.month + " · " + snapshot.actors.length + " executives");
    const cancel = new AbortController();
    const deadline = AbortSignal.any([signal, cancel.signal, AbortSignal.timeout(110_000)]);
    const monitor = setInterval(async () => {
      try {
        if ((await current())?.id !== id) cancel.abort();
      } catch { cancel.abort(); }
    }, 500);
    async function authorized(context, turnSignal) {
      // A stop while the model is reading a report must cancel the follow-up
      // even when it finishes before the next background cancellation poll.
      if ((await current())?.id !== id) cancel.abort();
      turnSignal.throwIfAborted();
      return complete(context, turnSignal);
    }
    const result = await convene(snapshot, authorized, deadline).finally(() => clearInterval(monitor));
    signal.throwIfAborted();
    if ((await current())?.id !== id) break;
    if (result.failed) {
      console.error("At least one turn failed. Check model access, plan limits and connectivity. Stopping after this batch.");
      remaining = 0;
    }
    await publish([id, remaining ? "more" : "last", result.payload].join(":"));
    // Leave the reply available until the main thread has consumed or abandoned it.
    const until = Date.now() + 125_000;
    while ((await current())?.id === id) {
      if (Date.now() >= until) return;
      await sleep(300, null, { signal });
    }
    if (remaining) await publish("ready");
  }
}

try {
  await run();
} catch (error) {
  if (!signal.aborted) {
    console.error(error.code === "EEXIST" ? "Intrigue.xml is in use. Close the other companion or check README for crash recovery." :
      error.code === "ENOENT" ? "Check the game directory and enable QoLInc once before login." :
      "Companion stopped. Check mod files, login and game permissions.");
    process.exitCode = 1;
  }
} finally {
  await rm(temp, { force: true });
  const contents = await readFile(reply, "utf8").catch(() => "");
  if (contents.startsWith("<Intrigue>" + session + ":")) await rm(reply, { force: true });
}
