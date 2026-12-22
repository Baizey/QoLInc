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
  assert.equal(snapshot.actors.length, 2);
  assert(!JSON.stringify(snapshot).includes("private"));
  const result = await convene(snapshot, async ({ messages }) => {
    const { actor } = JSON.parse(messages[0].content);
    const buying = actor.id === 2;
    if (buying) assert.deepEqual(actor.traits, ["Stubborn", "Cocky"]);
    else assert.equal(actor.name, "Ä\n[Active]\towner");
    const tool = (name, args = {}) => ({ role: "assistant", stopReason: "toolUse", content: [
      { type: "toolCall", name, id: name, arguments: args },
    ] });
    if (messages.length === 1) return tool(buying ? "list_investments" : "inspect_stores");
    const [item] = JSON.parse(messages.at(-1).content[0].text);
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
  console.log("Passed: C# market → two independent Pi tool loops (fake model) → C# trades and pricing.");
} finally {
  if (child.exitCode === null) child.kill();
}
