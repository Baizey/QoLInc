import { createInterface } from "node:readline/promises";
import { createModels } from "@earendil-works/pi-ai";
import { openaiCodexProvider } from "@earendil-works/pi-ai/providers/openai-codex";

const codex = openaiCodexProvider();

export const executiveOptions = Object.freeze({
  reasoning: "low", maxTokens: 1024, maxRetries: 0, transport: "sse", toolChoice: "required",
});

export function modelIds() {
  return codex.getModels().map(model => model.id);
}

async function prompt({ type, message, signal }) {
  if (type === "select") return "browser";
  if (type !== "manual_code") throw new Error(`Unexpected Codex login prompt: ${type}`);

  // Pi cancels the paste prompt when its browser callback wins. Don't echo codes.
  console.error(`${message} (input hidden)`);
  const terminal = createInterface({ input: process.stdin, terminal: !!process.stdin.isTTY });
  const closed = new AbortController();
  terminal.once("close", () => closed.abort());
  try {
    return await terminal.question("", { signal: AbortSignal.any([signal, closed.signal]) });
  } finally {
    terminal.close();
  }
}

export async function connect(modelId, loginSignal) {
  // Each collection has its own in-memory credentials; Pi handles OAuth refresh.
  const models = createModels();
  models.setProvider(codex);
  const model = models.getModel(codex.id, modelId);
  if (!model) throw new Error(`Unknown openai-codex model: ${modelId}. Choose from: ${modelIds().join(", ")}`);

  await models.login(codex.id, "oauth", {
    signal: loginSignal,
    prompt,
    notify(event) {
      if (event.type === "auth_url") console.error(`Open this URL in your browser to sign in with ChatGPT:\n${event.url}`);
    },
  }, { agentName: "qolinc" });
  return async (context, signal) => models.completeSimple(model, context, {
    ...executiveOptions, signal,
    headers: { originator: "qolinc" },
  });
}
