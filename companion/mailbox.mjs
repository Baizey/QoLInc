import { randomUUID } from "node:crypto";
import { readFile, rename, rm, stat, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";
import { convene, request } from "./meeting.mjs";
import { openJournal, pairReceipt, quote } from "./journal.mjs";
import { issueText } from "./failures.mjs";

export class FailedTurns extends Error {
  constructor() { super("Executive turn failed. Stopped before the next meeting."); }
}

// Both the real game and the disposable rehearsal exercise this transport.
// Only the caller supplies the provider; there is no fallback after login.
export async function runMailbox({ game, model, rounds, signal, connect, record, source }) {
  if (!Number.isInteger(rounds) || rounds < 1 || rounds > 12) throw new Error("Invalid meeting limit");
  const mods = join(game, "DLLMods");
  const settings = join(mods, "QoLIncSetting.txt");
  const reply = join(mods, "QoLInc", "Intrigue.xml");
  const session = randomUUID().replaceAll("-", "");
  const temp = reply + "." + session;
  const greeting = record ? "record" : "ready";
  const envelope = value => "<Intrigue>" + session + ":" + value + "</Intrigue>";
  // Re-read consent on every call, but decode a large unchanged snapshot once.
  let previous, parsed;
  async function current() {
    const contents = await readFile(settings, "utf8");
    if (contents !== previous) {
      parsed = request(contents, session);
      previous = contents;
    }
    return parsed;
  }

  async function publish(value) {
    signal.throwIfAborted();
    await writeFile(temp, envelope(value), { flag: "wx", mode: 0o600 });
    signal.throwIfAborted();
    await rename(temp, reply);
  }

  async function deliberate({ id, snapshot }) {
    const cancel = new AbortController();
    const active = AbortSignal.any([signal, cancel.signal]);
    async function check() {
      try {
        if ((await current())?.id !== id) cancel.abort();
      } catch { cancel.abort(); }
    }
    const monitor = setInterval(check, 500);
    async function authorized(context, turnSignal) {
      // Stop must also prevent a follow-up that beats the cancellation poll.
      await check();
      turnSignal.throwIfAborted();
      return complete(context, turnSignal);
    }
    try {
      return await convene(snapshot, authorized, active, !!journal);
    } finally {
      clearInterval(monitor);
    }
  }

  async function consumed(id) {
    const until = Date.now() + 125_000;
    while (Date.now() < until) {
      const message = await current();
      if (message?.id !== id) return message;
      await sleep(250, null, { signal });
    }
    throw new Error("No game acknowledgement");
  }

  let complete, journal;
  await stat(join(mods, "QoLInc", "CorporateIntrigue.cs"));
  await stat(settings);
  // Reserve the slot before opening a journal or initiating authentication.
  await writeFile(reply, envelope("starting"), { flag: "wx", mode: 0o600 });
  try {
    if (record) journal = await openJournal(record, model, source);
    signal.throwIfAborted();
    complete = await connect(model, signal);
    signal.throwIfAborted();
    await publish(greeting);
    if (source === "game") console.log("Ready. Development → Corporate Intrigue → select executives → Start Codex. Ctrl+C to stop.");
    const seen = new Set();
    while (rounds > 0) {
      await sleep(350, null, { signal });
      const meeting = await current();
      if (!meeting?.id || seen.has(meeting.id)) continue;
      const { id, snapshot } = meeting;
      await publish("busy");
      seen.add(id);
      rounds--;
      console.log(snapshot.month + " · " + snapshot.actors.length + " executives");
      const result = await deliberate(meeting);
      signal.throwIfAborted();
      if (!result || (await current())?.id !== id) break;
      if (result.failed) {
        for (const { actorId, issue } of result.failures) {
          const actor = snapshot.actors.find(a => a.id === actorId);
          console.error("#" + actorId + " " + quote(actor.name) + " · " + issueText(issue));
        }
        rounds = 0;
      }
      if (journal) {
        await journal.proposals(id, result.turns);
        signal.throwIfAborted();
        if ((await current())?.id !== id) break;
      }
      await publish([id, rounds ? "more" : "last", result.payload].join(":"));
      // A disappearing request can also mean the user stopped or reloaded.
      // Never infer success from the mailbox going idle.
      const message = await consumed(id);
      if (journal) {
        pairReceipt({ meetingId: id, turns: result.turns }, { meetingId: message?.receiptFor, results: message?.results });
        await journal.receipt(id, message.results);
        const counts = Object.entries(Object.groupBy(message.results, r => r.status));
        console.log("Receipt · " + counts.map(([status, rows]) => rows.length + " " + status).join(" · "));
        if (message.last) rounds = 0;
      } else if (result.failed) {
        console.error("Other orders may have taken effect. Check Activity for game results.");
      }
      if (result.failed) throw new FailedTurns();
      if (rounds) await publish(greeting);
    }
  } finally {
    try {
      await rm(temp, { force: true });
      const contents = await readFile(reply, "utf8").catch(() => "");
      if (contents.startsWith("<Intrigue>" + session + ":")) await rm(reply, { force: true });
    } finally {
      await journal?.close();
    }
  }
}
