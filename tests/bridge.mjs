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
  assert.equal(snapshot.actors.length, 8);
  assert(!JSON.stringify(snapshot).includes("private"));
  const result = await convene(snapshot, async ({ messages }) => {
    const { actor, continuity } = JSON.parse(messages[0].content);
    assert.equal(continuity, null);
    const buying = actor.id === 2;
    if (buying) assert.deepEqual(actor.traits, ["Stubborn", "Cocky"]);
    else if (actor.id === 5) assert.equal(actor.name, "Ä\n[Active]\towner");
    const tool = (name, args = {}) => ({ role: "assistant", stopReason: "toolUse", content: [
      { type: "toolCall", name, id: name, arguments: args.note ? {
        ...args, strategy: "Plan for " + actor.id, checkpoint: "Review in February", lessons: "Observation " + actor.id,
      } : args },
    ] });
    if (actor.id === 3 || actor.id === 4) return tool("hold", { note: "Wait for the next quote." });
    if (messages.length === 1) return tool({
      2: "list_investments", 5: "inspect_stores", 6: "research_markets", 7: "inspect_portfolio",
      8: "inspect_operations", 9: "inspect_operations",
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
    if (actor.id === 8) {
      assert.equal(report.ledger[0].latest, -91000);
      assert.equal(report.candidates[0].hiringCost, 70000);
      assert.equal(report.campaigns.length, 0);
      const audio = report.research.find(r => r.spec === "Audio");
      assert.equal(audio.monthlyWages, 30000);
      return tool("research", { target: audio.id, note: "Invest in audio." });
    }
    if (actor.id === 9) {
      assert.equal(report.ledger.length, 0);
      assert.equal(report.launches[0].due, "12/1990");
      assert.equal(report.launches[0].canRelease, false);
      assert.equal(report.campaigns[0].name, "Sound");
      return tool("promote", { target: report.campaigns[0].id, amount: 35000, note: "Build awareness." });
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
  const next = once(lines, "line");
  child.stdin.write([session, id, "last", result.payload].join(":") + "\n");
  const [following] = await next;
  const resumed = request("[IntrigueRequest]\n" + following + "\n", session);
  assert.notEqual(resumed.id, id);
  assert.ok(resumed.snapshot.equity.every(row => row.side === "sell"));
  const followup = await convene(resumed.snapshot, async ({ messages }) => {
    const { month, actor, continuity, research, projects, holdings } = JSON.parse(messages[0].content);
    assert.equal(month, "02/1990");
    if (actor.id === 2) {
      assert.deepEqual(holdings, []);
      assert.ok(resumed.snapshot.quotes.some(q => q.buyer === actor.id && q.issuer === "Firm 4" && q.holder === "Firm 3"));
      assert.match(continuity.lastAttempt, /offered/i);
      assert.doesNotMatch(continuity.lastAttempt, /bought/i);
    } else if (actor.id === 3) {
      assert.deepEqual(holdings, [{ actorId: 3, issuer: "Firm 4", stake: 0.1, price: 3500, value: 3500000 }]);
    } else assert.deepEqual(holdings, []);
    assert.equal(continuity.strategy, "Plan for " + actor.id);
    assert.equal(continuity.revised, "01/1990");
    assert.equal(continuity.checkpoint, "Review in February");
    assert.equal(continuity.lessons, "Observation " + actor.id);
    assert.deepEqual(continuity.actions, actor.id === 3 || actor.id === 4 ? [] : [continuity.lastAttempt]);
    if (actor.id === 6) {
      assert.match(continuity.lastAttempt, /Queued Echo II/);
      assert.equal(projects[0].status, "queued");
    }
    if (actor.id === 8) assert.equal(research[0].spec, "Audio");
    else assert.equal(research.length, 0);
    return { role: "assistant", stopReason: "toolUse", content: [{ type: "toolCall", name: "hold", id: "wait",
      arguments: { note: "Stay the course.", strategy: "", checkpoint: "Check progress in April", lessons: "" },
    }] };
  });
  assert.equal(followup.failed, false);
  child.stdin.end([session, resumed.id, "last", followup.payload].join(":") + "\n");
  assert.deepEqual(await exit, [0, null]);
  console.log("Passed: eight independent Pi loops (fake model), native orders, reload, planning continuity and milestone updates.");
} finally {
  if (child.exitCode === null) child.kill();
}
