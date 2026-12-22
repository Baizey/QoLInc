// Only these local codes cross the boundary to a terminal or a recording.
// Never classify by echoing provider text, tool arguments or a thrown message.
const issues = {
  provider: "Provider request failed",
  access: "Provider denied access (401/403)",
  rate: "Provider rate limit (429)",
  timeout: "Executive timed out",
  length: "Invalid executive response: output limit reached",
  response: "Invalid executive response",
  missing: "Executive made no tool call",
  mixed: "Executive must call exactly one action alone",
  tool: "Unavailable executive tool",
  id: "Invalid tool call id",
  arguments: "Invalid tool arguments",
  json: "Invalid JSON in tool arguments",
  target: "Invalid action target",
  amount: "Invalid action amount",
  quote: "Invalid investment quote or share count",
  budget: "Executive reached the emergency call limit without a decision",
  internal: "Companion could not process this turn",
};
for (const key of ["note", "strategy", "checkpoint", "lessons"]) {
  const field = key === "note" ? "board minute" : key;
  issues[key] = "Invalid " + field;
  issues[key + "Length"] = "Overlong " + field;
}

export function issueText(code) {
  if (typeof code !== "string" || !Object.hasOwn(issues, code)) throw new Error("Unknown turn issue");
  return issues[code];
}

export class TurnFault extends Error {
  constructor(code) {
    super(issueText(code));
    this.code = code;
  }
}

export function providerFault(error) {
  const status = error?.status ?? error?.statusCode;
  return new TurnFault(status === 429 ? "rate" : status === 401 || status === 403 ? "access" : "provider");
}
