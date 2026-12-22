import { parseArgs } from "node:util";
import { connect, modelIds } from "./provider.mjs";
import { emergencyCallLimit } from "./executive.mjs";
import { concurrentExecutives } from "./meeting.mjs";
import { FailedTurns, runMailbox } from "./mailbox.mjs";

const { values } = parseArgs({ options: {
  models: { type: "boolean" }, model: { type: "string" }, game: { type: "string" },
  rounds: { type: "string", default: "1" }, record: { type: "string" },
} });
if (values.models) {
  console.log(modelIds().join("\n"));
  process.exit(0);
}
if (!values.game || !modelIds().includes(values.model) || !/^(?:[1-9]|1[0-2])$/.test(values.rounds) || values.record === "") {
  console.error('Use --models or --game "/path/to/Software Inc" --model <catalog ID> [--rounds 1..12] [--record NEW.jsonl]');
  process.exit(2);
}
const stop = new AbortController();
for (const name of ["SIGINT", "SIGTERM"]) process.once(name, () => stop.abort());
console.log(`ChatGPT plan · ${values.model} · up to ${values.rounds} monthly meetings, ${concurrentExecutives} executives at a time.`);
console.log(`Aim: 3 calls per executive per meeting. Emergency cutoff: ${emergencyCallLimit}.`);
console.log("Selected company and market data go to OpenAI only after in-game confirmation.");
if (values.record) console.log("Local recording enabled: briefings, reports, plans, public minutes, orders and game receipts.");
try {
  await runMailbox({ ...values, rounds: Number(values.rounds), signal: stop.signal, connect, source: "game" });
} catch (error) {
  if (!stop.signal.aborted) {
    console.error(error instanceof FailedTurns ? error.message :
      error.code === "EEXIST" ? "Intrigue.xml is in use or the requested log already exists. See README for recovery." :
      error.code === "ENOENT" ? "Check the game directory, mod installation and log directory." :
      "Companion stopped. Check mod files, login, plan limits and local file permissions.");
    process.exitCode = 1;
  }
}
