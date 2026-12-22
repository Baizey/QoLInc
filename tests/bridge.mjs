import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { createInterface } from "node:readline";
import { request, convene } from "../companion/meeting.mjs";

// Run the actual game-side encoder and validator against a fake Pi transport.
const child = spawn(process.argv[2], process.argv.slice(3), { stdio: ["pipe", "pipe", "inherit"] });
const exit = once(child, "exit");
try {
  const lines = createInterface({ input: child.stdout });
  const [line] = await once(lines, "line");
  const session = line.split(":")[0];
  const settings = "[Other]\r\nprivate\r\n[IntrigueRequest]\r\n" + line + "\r\n";
  assert.equal(request(settings, "wrong"), null);
  assert.equal(request(settings.slice(0, -2), session), null);
  const { id, snapshot } = request(settings, session);
  assert.equal(snapshot.month, "01/1990");
  assert.equal(snapshot.actors.length, 4);
  assert(!JSON.stringify(snapshot).includes("private"));
  const result = await convene(snapshot, async ({ messages }) => {
    const { actor } = JSON.parse(messages[0].content);
    const buying = actor.id === 2;
    if (buying) assert.deepEqual(actor.traits, ["Stubborn", "Cocky"]);
    else if (actor.id === 5) assert.equal(actor.name, "Ä\n[Active]\towner");
    const tool = (name, args = {}) => ({ role: "assistant", stopReason: "toolUse", content: [
      { type: "toolCall", name, id: name, arguments: args },
    ] });
    if (messages.length === 1) return tool({
      2: "list_investments", 5: "inspect_stores", 6: "research_markets", 7: "inspect_portfolio",
    }[actor.id]);
    const report = JSON.parse(messages.at(-1).content[0].text);
    if (actor.id === 6) {
      assert.equal(report.markets[0].leader, "Inc Inc");
      assert.equal(report.markets[0].topProduct, "Sonic");
      const sequel = report.opportunities.find(option => option.predecessor === "Echo");
      assert(!report.opportunities.some(option => option.predecessor === "Mix"));
      return tool("develop", { target: sequel.id, note: "Challenge Sonic with a sequel." });
    }
    if (actor.id === 7) {
      assert.deepEqual(report.releases.map(r => r.name), ["Mix"]);
      return tool("reprice", { target: report.releases[0].id, amount: 8500, note: "Try a lower entry price." });
    }
    const [item] = report;
    if (buying) {
      assert.equal(item.price, 3000);
      return tool("buy", { target: item.id, amount: 100, note: "Build a position." });
    }
    assert.equal(item.cut, 1500);
    return tool("cut", { amount: 1400, note: "Compete on fees." });
  });
  assert.equal(result.failed, false);
  child.stdin.end([session, id, "last", result.payload].join(":") + "\n");
  assert.deepEqual(await exit, [0, null]);
  console.log("Passed: C# market → four independent Pi tool loops (fake model) → C# pricing, trade, store and queued sequel.");
} finally {
  if (child.exitCode === null) child.kill();
}
