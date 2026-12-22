import { decide } from "./executive.mjs";

const text = s => Buffer.from(s, "base64").toString("utf8");
const encode = s => Buffer.from(s).toString("base64");
function number(s) {
  if (!s || !Number.isFinite(Number(s))) throw new Error("Invalid market figure");
  return Number(s);
}
function uint(s, minimum = 0) {
  const value = Number(s);
  if (!/^\d+$/.test(s) || value < minimum || value > 0xffffffff) throw new Error("Invalid market integer");
  return value;
}

// Mirror Meeting.cs. Read only the single complete line belonging to our session.
export function request(settings, session) {
  const line = /^\[IntrigueRequest\]\r?\n([^\r\n]+)\r?\n/m.exec(settings)?.[1];
  if (!line || !line.startsWith(session + ":")) return null;
  if (!/^[a-f0-9]{32}:[a-f0-9]{32}:[A-Za-z0-9+/]+=*$/.test(line) || line.length > 1024 * 1024)
    throw new Error("Invalid meeting envelope");
  const [, id, payload] = line.split(":");
  const snapshot = {
    actors: [], stores: [], quotes: [], markets: [], releases: [], projects: [], opportunities: [], financials: [],
  };
  const rows = text(payload).replace(/\n$/, "").split("\n");
  for (const row of rows) {
    const [tag, ...f] = row.split("\t");
    if (tag === "month" && f.length === 1 && /^\d{2}\/\d{4}$/.test(f[0])) snapshot.month = f[0];
    else if (tag === "store" && f.length === 4) snapshot.stores.push({
      owner: text(f[0]), name: text(f[1]), share: number(f[2]), cut: number(f[3]),
    });
    else if (tag === "actor" && f.length === 10) snapshot.actors.push({
      id: uint(f[0]), name: text(f[1]), lead: text(f[2]), traits: text(f[3]).split("\n").filter(Boolean),
      creativity: number(f[4]), savvy: number(f[5]), cash: number(f[6]), fans: number(f[7]),
      cut: f[8] === "-1" ? null : number(f[8]), memory: text(f[9]),
    });
    else if (tag === "quote" && f.length === 9) snapshot.quotes.push({
      id: number(f[0]), buyer: number(f[1]), issuer: text(f[2]), holder: text(f[3]), price: number(f[4]),
      maxShares: number(f[5]), totalShares: number(f[6]), fans: number(f[7]), owned: number(f[8]),
    });
    else if (tag === "market" && f.length === 8) snapshot.markets.push({
      actorId: uint(f[0]), category: text(f[1]), recognition: number(f[2]), totalUsers: number(f[3]),
      leader: text(f[4]), topProduct: text(f[5]), topUsers: number(f[6]), topPrice: number(f[7]),
    });
    else if (tag === "release" && f.length === 10 && /^[01]$/.test(f[9])) snapshot.releases.push({
      actorId: uint(f[0]), id: uint(f[1]), category: text(f[2]), name: text(f[3]), users: number(f[4]),
      lifetimeUnits: number(f[5]), price: number(f[6]), minimum: uint(f[7]), maximum: uint(f[8]), subscription: f[9] === "1",
    });
    else if (tag === "project" && f.length === 4) snapshot.projects.push({
      actorId: uint(f[0]), category: text(f[1]), name: text(f[2]), status: text(f[3]),
    });
    else if (tag === "opportunity" && f.length === 4) snapshot.opportunities.push({
      actorId: uint(f[0]), id: uint(f[1], 1), category: text(f[2]), predecessor: text(f[3]),
    });
    else if (tag === "financial" && f.length === 3) snapshot.financials.push({
      actorId: uint(f[0]), delta: number(f[1]), months: uint(f[2]),
    });
    else throw new Error("Invalid market record");
  }
  const ids = new Set(snapshot.actors.map(actor => actor.id));
  if (!snapshot.month || !ids.size || ids.size > 6 || ids.size !== snapshot.actors.length)
    throw new Error("Invalid meeting roster");
  for (const rows of [snapshot.markets, snapshot.releases, snapshot.projects, snapshot.opportunities, snapshot.financials]) {
    if (rows.some(row => !ids.has(row.actorId))) throw new Error("Invalid market actor");
  }
  if (new Set(snapshot.financials.map(row => row.actorId)).size !== snapshot.financials.length)
    throw new Error("Duplicate financial record");
  return { id, snapshot };
}

export async function convene(snapshot, complete, signal) {
  let failed = false;
  const rows = await Promise.all(snapshot.actors.map(async actor => {
    try {
      const order = await decide(snapshot, actor, complete, signal);
      return [actor.id, order.kind, order.target, order.amount, encode(order.note)].join("\t");
    } catch {
      // Do not forward provider diagnostics, prompts or authentication material to the game.
      failed = true;
      return [actor.id, "error", 0, 0, encode("No valid decision returned.")].join("\t");
    }
  }));
  return { failed, payload: encode(rows.join("\n")) };
}
