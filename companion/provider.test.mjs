import assert from "node:assert/strict";
import test from "node:test";
import { openaiCodexProvider } from "@earendil-works/pi-ai/providers/openai-codex";
import { createModels } from "@earendil-works/pi-ai";
import { connect, modelIds } from "./provider.mjs";
import { decide } from "./executive.mjs";

test("lists only Pi's bundled openai-codex chat models offline", () => {
  const ids = modelIds();
  assert.ok(ids.includes("gpt-6.3-astra"));
  assert.deepEqual(ids, openaiCodexProvider().getModels().map(model => model.id));
});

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
    transport: "sse", maxRetries: 0, fetch: () => { throw new Error("offline"); },
    onPayload(payload) { body = payload; throw new Error("captured"); },
  });
  await assert.rejects(decide({ month: "01/1990", stores: [], quotes: [] }, { id: 2, cut: 1500 }, intercept), /captured/);
  assert.equal(body.model, "gpt-6-luna");
  assert.equal(body.store, false);
  assert(body.input.some(item => item.role === "developer"));
  const tools = body.input.find(item => item.type === "additional_tools").tools;
  assert.deepEqual(tools.map(tool => tool.name).sort(), ["buy", "cut", "hold", "inspect_stores", "list_investments"]);

  const meeting = {
    month: "02/1990", stores: [], quotes: [], releases: [{ actorId: 2, id: 1, name: "Echo" }],
    opportunities: [{ actorId: 2, id: 2, predecessor: "Echo" }],
  };
  const consult = context => context.messages.length > 1 ? intercept(context) : {
    role: "assistant", provider: provider.id, api: model.api, model: model.id, stopReason: "toolUse", timestamp: Date.now(),
    usage: { input: 100, output: 20, cacheRead: 0, cacheWrite: 0, totalTokens: 120 },
    content: ["inspect_portfolio", "research_markets"].map((name, i) => ({
      type: "toolCall", name, id: "call_" + i + "|fc_" + i, arguments: {},
    })),
  };
  await assert.rejects(decide(meeting, { id: 2, cut: null }, consult), /captured/);
  const unlocked = body.input.find(item => item.type === "additional_tools").tools.map(tool => tool.name);
  assert(unlocked.includes("develop") && unlocked.includes("reprice") && !unlocked.includes("cut"));
  assert.equal(body.input.filter(item => item.type === "function_call_output").length, 2);
});

test("rejects missing and unsupported model IDs before login instead of choosing a fallback", async () => {
  for (const id of [undefined, "", "gpt-4o", "openai/gpt-6.3-astra"]) {
    await assert.rejects(connect(id), /Unknown openai-codex model/);
  }
});
