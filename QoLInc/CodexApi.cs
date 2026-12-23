using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QoLInc
{
    internal class CodexApi
    {
        public const string Model = "gpt-6-luna";
        private const string Endpoint = "https://chatgpt.com/backend-api/codex/responses";
        private readonly CodexLogin login;

        public CodexApi(CodexLogin login)
        {
            this.login = login;
        }

        public List<Map> Complete(string instructions, List<object> input, List<object> tools, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                using (CancellationTokenSource session = login.Link(cancel))
                {
                    string body = Json.Write(Request(instructions, input, tools));
                    return Parse(Post(body, session.Token), session.Token);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (CodexFault) { throw; }
            catch (Exception) { throw new CodexFault("Codex request failed."); }
        }

        private string Post(string body, CancellationToken cancel)
        {
            for (int attempt = 0; ; attempt++)
            {
                cancel.ThrowIfCancellationRequested();
                string token = login.Access(cancel);
                try
                {
                    return CodexHttp.Post(Endpoint, "application/json", body, Headers(token), cancel);
                }
                catch (CodexFault fault)
                {
                    if (fault.Status != 401 || attempt != 0) throw;
                    login.Invalidate(token);
                }
            }
        }

        internal static Map Headers(string token)
        {
            // The account claim is a routing hint. Authentication is up to the server.
            string account;
            try
            {
                string[] parts = token.Split('.');
                if (parts.Length != 3 || parts[0].Length == 0 || parts[2].Length == 0) throw new FormatException();
                string payload = parts[1].Replace('-', '+').Replace('_', '/');
                byte[] bytes = Convert.FromBase64String(payload.PadRight((payload.Length + 3) / 4 * 4, '='));
                Map claims = (Map)Json.Read(new UTF8Encoding(false, true).GetString(bytes));
                account = Json.Text((Map)claims["https://api.openai.com/auth"], "chatgpt_account_id");
                if (String.IsNullOrEmpty(account)) throw new FormatException();
                foreach (char c in token) if (c < '!' || c > '~') throw new FormatException();
                foreach (char c in account) if (c < '!' || c > '~') throw new FormatException();
            }
            catch (Exception) { throw new CodexFault("Invalid Codex account."); }
            return Json.Obj("Authorization", "Bearer " + token, "chatgpt-account-id", account,
                "OpenAI-Beta", "responses=experimental", "originator", "qolinc", "Accept", "text/event-stream");
        }

        internal static Map Request(string instructions, List<object> input, List<object> tools)
        {
            // With store:false, replay the whole turn with the currently available tools.
            List<object> items = new List<object>();
            items.Add(Json.Obj("type", "additional_tools", "role", "developer", "tools", tools));
            items.Add(Json.Obj("role", "developer", "content", instructions));
            Map text = Json.Obj("type", "input_text", "text", Json.Text((Map)input[0], "content"));
            items.Add(Json.Obj("role", "user", "content", new object[] { text }));
            for (int i = 1; i < input.Count; i++) items.Add(input[i]);
            return Json.Obj("model", Model, "store", false, "stream", true, "input", items,
                "text", Json.Obj("verbosity", "low"), "include", new string[] { "reasoning.encrypted_content" },
                "reasoning", Json.Obj("effort", "none", "summary", "auto"),
                "tool_choice", "required", "parallel_tool_calls", true);
        }

        private static IEnumerable<string> Events(string stream, CancellationToken cancel)
        {
            StringBuilder data = new StringBuilder();
            using (StringReader reader = new StringReader(stream))
            {
                if (reader.Peek() == '\uFEFF') reader.Read();
                for (;;)
                {
                    cancel.ThrowIfCancellationRequested();
                    string line = reader.ReadLine();
                    if (String.IsNullOrEmpty(line))
                    {
                        if (data.Length > 0) yield return data.ToString().Trim();
                        data.Length = 0;
                        if (line == null) yield break;
                    }
                    else if (line.StartsWith("data:", StringComparison.Ordinal))
                        data.Append(line, 5, line.Length - 5).Append('\n');
                }
            }
        }

        private static CodexFault Invalid()
        {
            return new CodexFault("Invalid Codex response.");
        }

        private static object Field(Map item, string key)
        {
            object value;
            return item != null && item.TryGetValue(key, out value) ? value : null;
        }

        private static string Required(Map item, string key)
        {
            string value = Json.Text(item, key);
            if (String.IsNullOrWhiteSpace(value)) throw Invalid();
            return value;
        }

        private static Map ReadObject(string json)
        {
            Map item;
            try { item = Json.Read(json) as Map; }
            catch (Exception) { throw Invalid(); }
            if (item == null) throw Invalid();
            return item;
        }

        internal static List<Map> Parse(string stream, CancellationToken cancel)
        {
            // Deltas may interleave. Only complete items, in output-index order, can authorize calls.
            if (stream == null) throw Invalid();
            Dictionary<long, Map> done = new Dictionary<long, Map>();
            Dictionary<long, Map> pending = new Dictionary<long, Map>();
            foreach (string data in Events(stream, cancel))
            {
                if (data.Length == 0) continue;
                if (data == "[DONE]") break;
                Map frame = ReadObject(data);
                string type = Required(frame, "type");
                if (type == "error" || type == "response.failed" || type == "response.cancelled")
                    throw new CodexFault("Codex request failed.");
                if (type == "response.incomplete") break;
                if (type == "response.completed" || type == "response.done")
                {
                    Map response = Field(frame, "response") as Map;
                    if (response == null || pending.Count != 0 || Field(response, "error") != null ||
                        Field(response, "incomplete_details") != null || !Completed(response)) break;
                    return Output(done, Field(response, "output"), cancel);
                }
                if (type != "response.output_item.added" && type != "response.output_item.done") continue;
                Map item = Field(frame, "item") as Map;
                object index = Field(frame, "output_index") ?? (long)done.Count;
                if (!(index is long) || (long)index < 0 || item == null || done.ContainsKey((long)index)) throw Invalid();
                long slot = (long)index;
                if (type == "response.output_item.added")
                {
                    if (pending.ContainsKey(slot)) throw Invalid();
                    pending.Add(slot, item);
                }
                else
                {
                    Map start;
                    if (pending.TryGetValue(slot, out start) && !SameItem(start, item)) throw Invalid();
                    pending.Remove(slot);
                    done.Add(slot, item);
                }
            }
            throw new CodexFault("Incomplete Codex response.");
        }

        private static bool Completed(Map item)
        {
            return Field(item, "status") == null || Json.Text(item, "status") == "completed";
        }

        private static bool SameItem(Map first, Map last)
        {
            return Json.Text(first, "type") == Json.Text(last, "type") &&
                Json.Text(first, "id") == Json.Text(last, "id") && Json.Text(first, "call_id") == Json.Text(last, "call_id");
        }

        private static List<Map> Output(Dictionary<long, Map> done, object terminal, CancellationToken cancel)
        {
            // Some streams omit the terminal output array; others provide encrypted reasoning only there.
            List<object> items = terminal as List<object>;
            if (terminal != null && items == null) throw Invalid();
            int count = items == null ? 0 : items.Count;
            if (count != 0 && done.Count != 0 && count != done.Count) throw Invalid();
            List<Map> output = new List<Map>();
            HashSet<string> calls = new HashSet<string>();
            HashSet<string> ids = new HashSet<string>();
            for (int i = 0; i < Math.Max(count, done.Count); i++)
            {
                cancel.ThrowIfCancellationRequested();
                Map last = count == 0 ? null : items[i] as Map;
                Map item = last;
                if (done.Count != 0 && !done.TryGetValue(i, out item)) throw Invalid();
                if (item == null || !Completed(item) || (count != 0 &&
                    (last == null || !Completed(last) || !SameItem(item, last)))) throw Invalid();
                string type = Required(item, "type");
                Map replay = Json.Obj("type", type);
                if (Field(item, "id") != null)
                {
                    string itemId = Required(item, "id");
                    if (!ids.Add(itemId)) throw Invalid();
                    replay["id"] = itemId;
                }
                if (type == "function_call")
                {
                    string id = Required(item, "call_id");
                    string arguments = Required(item, "arguments");
                    if (!calls.Add(id) || (last != null && (arguments != Json.Text(last, "arguments") ||
                        Json.Text(item, "name") != Json.Text(last, "name")))) throw Invalid();
                    ReadObject(arguments);
                    replay["call_id"] = id;
                    replay["name"] = Required(item, "name");
                    replay["arguments"] = arguments;
                    replay["status"] = "completed";
                    if (Field(item, "namespace") != null) replay["namespace"] = Required(item, "namespace");
                }
                else if (type == "reasoning")
                {
                    replay["encrypted_content"] = Required(Field(item, "encrypted_content") == null ? last : item, "encrypted_content");
                    replay["summary"] = Parts(Field(item, "summary") ?? new List<object>(), "summary_text");
                }
                else if (type == "message" && Json.Text(item, "role") == "assistant")
                {
                    replay["role"] = "assistant";
                    replay["status"] = "completed";
                    replay["content"] = Parts(Field(item, "content"), "output_text");
                    string phase = Json.Text(item, "phase");
                    if (phase == "commentary" || phase == "final_answer") replay["phase"] = phase;
                }
                else throw Invalid();
                output.Add(replay);
            }
            if (calls.Count == 0) throw new CodexFault("Missing Codex tool call.");
            return output;
        }

        private static List<object> Parts(object content, string type)
        {
            List<object> parts = content as List<object>;
            if (parts == null) throw Invalid();
            List<object> result = new List<object>();
            foreach (object value in parts)
            {
                Map part = value as Map;
                if (part == null || Json.Text(part, "type") != type || Json.Text(part, "text") == null) throw Invalid();
                Map text = Json.Obj("type", type, "text", part["text"]);
                if (type == "output_text") text["annotations"] = new object[0];
                result.Add(text);
            }
            return result;
        }
    }
}
