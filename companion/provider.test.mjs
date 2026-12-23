import assert from "node:assert/strict";
import test from "node:test";
import { openaiCodexProvider } from "@earendil-works/pi-ai/providers/openai-codex";
import { createModels } from "@earendil-works/pi-ai";
import { connect, executiveOptions, modelIds } from "./provider.mjs";
import { decide } from "./executive.mjs";

test("lists only Pi's bundled openai-codex chat models offline", () => {
  const ids = modelIds();
  assert.ok(ids.includes("gpt-6.3-astra"));
  assert.deepEqual(ids, openaiCodexProvider().getModels().map(model => model.id));
});

function checkPlanSchema(tools, returning) {
  for (const { name, parameters } of tools) {
    assert.equal(parameters.additionalProperties, false);
    if (["inspect_stores", "list_investments", "inspect_portfolio", "research_markets", "inspect_operations"].includes(name)) {
      assert.deepEqual(parameters.properties, {});
      continue;
    }
    assert.deepEqual(parameters.required, Object.keys(parameters.properties));
    assert.deepEqual(parameters.required.slice(-4), ["note", "strategy", "checkpoint", "lessons"]);
    for (const [field, limit] of Object.entries({ note: 140, strategy: 360, checkpoint: 180, lessons: 240 })) {
      const schema = parameters.properties[field];
      assert.equal(schema.type, "string");
      assert.equal(schema.maxLength, limit);
      assert.equal(schema.minLength, field === "note" || (!returning && field !== "lessons") ? 1 : 0);
    }
  }
}

test("Pi converts the briefing and game-only tools into a Luna subscription request offline", async () => {
  const claims = { "https://api.openai.com/auth": { chatgpt_account_id: "dummy" } };
  const access = "dummy." + btoa(JSON.stringify(claims)) + ".dummy";
  const models = createModels({ credentials: {
    read: async () => ({ type: "oauth", access, refresh: "dummy", expires: Date.now() + 1_000_000 }),
  } });
  const provider = openaiCodexProvider();
  models.setProvider(provider);
  const model = models.getModel(provider.id, "gpt-6-luna");
  let body;
  const intercept = context => models.completeSimple(model, context, {
    ...executiveOptions, fetch: () => { throw new Error("offline"); },
    onPayload(payload) { body = payload; throw new Error("captured"); },
  });
  await assert.rejects(decide({ month: "01/1990", stores: [], quotes: [] }, { id: 2, cut: 1500 }, intercept), /Provider request failed/);
  assert.equal(body.model, "gpt-6-luna");
  assert.equal(body.reasoning.effort, "low");
  assert.equal(body.store, false);
  assert(body.input.some(item => item.role === "developer"));
  const tools = body.input.find(item => item.type === "additional_tools").tools;
  assert.deepEqual(tools.map(tool => tool.name).sort(), ["cut", "hold", "inspect_stores", "list_investments"]);
  checkPlanSchema(tools, false);

  const meeting = {
    month: "02/1990", stores: [], quotes: [{ id: 1, buyer: 2, maxShares: 25 }], releases: [{ actorId: 2, id: 1, name: "Echo" }],
    continuity: [{ actorId: 2, strategy: "Grow through sequels.", checkpoint: "Review Echo in June.", lessons: "",
      revised: "01/1990", lastAttempt: "01/1990: Hold", actions: [] }],
    opportunities: [{ actorId: 2, id: 2, predecessor: "Echo" }],
    launches: [{ actorId: 2, id: 3, canRelease: true, maxDelay: 2 }],
    campaigns: [{ actorId: 2, id: 4, maxBudget: 640 }],
    research: [{ actorId: 2, id: 0, patent: false, monthlyWages: 930 }, { actorId: 2, id: 5, monthlyWages: 480.75 }],
    candidates: [{ actorId: 2, id: 6 }, { actorId: 3, id: 7, name: "Private rival candidate" }],
  };
  const consult = context => context.messages.length > 1 ? intercept(context) : {
    role: "assistant", provider: provider.id, api: model.api, model: model.id, stopReason: "toolUse", timestamp: Date.now(),
    usage: { input: 100, output: 20, cacheRead: 0, cacheWrite: 0, totalTokens: 120 },
    content: ["inspect_portfolio", "research_markets", "inspect_operations", "list_investments"].map((name, i) => ({
      type: "toolCall", name, id: "call_" + i + "|fc_" + i, arguments: {},
    })),
  };
  await assert.rejects(decide(meeting, { id: 2, cut: null }, consult), /Provider request failed/);
  assert.equal(body.reasoning.effort, "low");
  const unlocked = body.input.find(item => item.type === "additional_tools").tools;
  assert.deepEqual(unlocked.map(tool => tool.name).sort(), [
    "appoint", "buy", "delay", "develop", "hold", "inspect_operations", "inspect_portfolio", "inspect_stores",
    "list_investments", "promote", "release", "reprice", "research", "research_markets",
  ]);
  checkPlanSchema(unlocked, true);
  for (const [name, id] of [["release", 3], ["delay", 3], ["promote", 4], ["research", 5], ["appoint", 6]]) {
    const { parameters } = unlocked.find(tool => tool.name === name);
    assert.deepEqual(parameters.properties.target.enum, [id]);
    assert.deepEqual(parameters.required.slice(0, -4), ["delay", "promote"].includes(name) ? ["target", "amount"] : ["target"]);
  }
  const report = unlocked.find(tool => tool.name === "inspect_operations");
  assert.match(report.description, /closed month/);
  assert.match(report.description, /monthlyWages estimated/);
  assert.match(unlocked.find(tool => tool.name === "research").description, /losing its progress.*Patent work/);
  const results = body.input.filter(item => item.type === "function_call_output");
  assert.equal(results.length, 4);
  assert.match(JSON.stringify(results[2]), /maxBudget/);
  assert.match(JSON.stringify(results[2]), /480\.75/);
  assert.doesNotMatch(JSON.stringify(body), /Private rival candidate/);
});

test("rejects missing and unsupported model IDs before login instead of choosing a fallback", async () => {
  for (const id of [undefined, "", "gpt-4o", "openai/gpt-6.3-astra"]) {
    await assert.rejects(connect(id), /Unknown openai-codex model/);
  }
});
