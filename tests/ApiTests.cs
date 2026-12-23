using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Threading;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QoLInc
{
    internal static class ApiTests
    {
        private static void Check(bool value, string message)
        {
            if (!value) throw new Exception(message);
        }

        private static void Reject(Action action)
        {
            try { action(); }
            catch (CodexFault fault)
            {
                Check(!fault.Message.Contains("sensitive") && fault.InnerException == null, "Leaked provider data");
                return;
            }
            throw new Exception("Expected a safe Codex failure");
        }

        private static string Token(string account)
        {
            Map claims = Json.Obj("marker", "???", "https://api.openai.com/auth", Json.Obj("chatgpt_account_id", account));
            string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(Json.Write(claims)));
            return "dummy." + encoded.Replace('+', '-').Replace('/', '_').TrimEnd('=') + ".dummy";
        }

        private static void Headers()
        {
            string token = Token("test-account");
            Map headers = CodexApi.Headers(token);
            Check((string)headers["Authorization"] == "Bearer " + token && (string)headers["chatgpt-account-id"] == "test-account" &&
                (string)headers["originator"] == "qolinc" && (string)headers["OpenAI-Beta"] == "responses=experimental" &&
                (string)headers["Accept"] == "text/event-stream", "Wrong subscription headers");
            foreach (string invalid in new string[] { "sensitive", "dummy.e30.dummy", Token(null), Token("sensitive\r\nheader"), token + "\n" })
                Reject(delegate { CodexApi.Headers(invalid); });
        }

        private static string Frame(Map frame)
        {
            return "data: " + Json.Write(frame) + "\r\n\r\n";
        }

        private static string Item(string kind, int index, Map item)
        {
            return Frame(Json.Obj("type", "response.output_item." + kind, "output_index", index, "item", item));
        }

        private static string End(params object[] output)
        {
            return Frame(Json.Obj("type", "response.completed", "response", Json.Obj("status", "completed", "output", output)));
        }

        private static Map Call(string id, string name, string args)
        {
            return Json.Obj("type", "function_call", "id", "fc_" + id, "call_id", id, "name", name, "arguments", args);
        }

        private static void Pool()
        {
            // Inspect configuration only. No DNS, sockets, credentials or provider requests.
            int global = ServicePointManager.DefaultConnectionLimit;
            HttpWebRequest api = (HttpWebRequest)WebRequest.Create(CodexHttp.Responses);
            HttpWebRequest auth = (HttpWebRequest)WebRequest.Create("https://auth.openai.com/oauth/token");
            api.Proxy = auth.Proxy = null;
            int prior = api.ServicePoint.ConnectionLimit, authLimit = auth.ServicePoint.ConnectionLimit;
            try
            {
                api.ServicePoint.ConnectionLimit = 2;
                CodexHttp.ConfigurePool(api);
                Check(api.ServicePoint.ConnectionLimit == 24, "Executive pool throttled by per-host default");
                const int higher = CodexHttp.ConcurrentExecutives + 1;
                api.ServicePoint.ConnectionLimit = higher;
                CodexHttp.ConfigurePool(api);
                CodexHttp.ConfigurePool(auth);
                Check(api.ServicePoint.ConnectionLimit == higher && auth.ServicePoint.ConnectionLimit == authLimit &&
                    ServicePointManager.DefaultConnectionLimit == global, "Changed unrelated or larger connection limits");
            }
            finally { api.ServicePoint.ConnectionLimit = prior; }
        }

        private static void Continuation()
        {
            Map first = Call("a", "inspect_stores", "{}");
            Map second = Call("b", "list_investments", "{}");
            Map reasoning = Json.Obj("type", "reasoning", "id", "rs_1", "summary", new object[0]);
            Map message = Json.Obj("type", "message", "role", "assistant", "id", "msg_1", "phase", "commentary",
                "content", new object[] { Json.Obj("type", "output_text", "text", "Looking up reports") });
            string stream = "\uFEFF: comment\r\nevent: response.created\r\ndata: {\r\ndata:\"type\":\"response.created\"}\r\n\r\n" +
                Item("done", 0, reasoning) + Item("done", 1, message) + Item("added", 2, Call("a", "inspect_stores", "")) +
                Frame(Json.Obj("type", "response.function_call_arguments.delta", "output_index", 2, "delta", "{")) +
                Item("done", 3, second) + Item("done", 2, first);
            reasoning["encrypted_content"] = "opaque";
            List<Map> output = CodexApi.Parse(stream + End(reasoning, message, first, second) + "data: [DONE]\n\n", CancellationToken.None);
            Check(output.Count == 4 && (string)output[0]["encrypted_content"] == "opaque" && (string)output[1]["phase"] == "commentary" &&
                (string)output[2]["call_id"] == "a" && (string)output[3]["id"] == "fc_b" && (string)output[3]["arguments"] == "{}" &&
                (string)output[3]["status"] == "completed", "Lost or reordered replay items");

            List<object> input = new List<object> { Json.Obj("role", "user", "content", "brief") };
            foreach (Map item in output) input.Add(item);
            foreach (string id in new string[] { "a", "b" })
                input.Add(Json.Obj("type", "function_call_output", "call_id", id, "output", "[]"));
            List<object> tools = new List<object> { Json.Obj("type", "function", "name", "hold", "strict", true,
                "parameters", Json.Obj("type", "object", "properties", Json.Obj(), "additionalProperties", false)) };
            Map body = (Map)Json.Read(Json.Write(CodexApi.Request("rules", input, tools)));
            Check((string)body["model"] == "gpt-6-luna" && (bool)body["stream"] && !(bool)body["store"] &&
                (string)body["tool_choice"] == "required" && (bool)body["parallel_tool_calls"] && !body.ContainsKey("max_output_tokens") &&
                Json.Text((Map)body["text"], "verbosity") == "low" && Json.Text((Map)body["reasoning"], "effort") == "low" &&
                Json.Text((Map)body["reasoning"], "summary") == "auto" && (string)((List<object>)body["include"])[0] == "reasoning.encrypted_content",
                "Wrong Luna parameters");
            List<object> items = (List<object>)body["input"];
            Map declarations = (Map)items[0];
            Check(!body.ContainsKey("tools") && !body.ContainsKey("instructions") && !body.ContainsKey("previous_response_id") &&
                Json.Text(declarations, "type") == "additional_tools" && Json.Text(declarations, "role") == "developer" &&
                Json.Write(declarations["tools"]) == Json.Write(tools) && Json.Text((Map)items[1], "role") == "developer" &&
                Json.Text((Map)items[1], "content") == "rules" && Json.Text((Map)items[2], "role") == "user" &&
                Json.Text((Map)((List<object>)((Map)items[2])["content"])[0], "text") == "brief", "Wrong Luna prompt");
            Check(input.Count == 7 && items.Count == 9, "Mutated conversation");
            for (int i = 1; i < input.Count; i++) Check(Json.Write(items[i + 2]) == Json.Write(input[i]), "Changed replay item");
        }

        private static void Streams()
        {
            Map call = Call("a", "hold", "{\"note\":\"Steady\"}");
            string done = Item("done", 0, call);
            string terminal = "data:{\"type\":\"response.done\",\"response\":{}}";
            Check(CodexApi.Parse(done + terminal, CancellationToken.None).Count == 1 &&
                CodexApi.Parse(End(call), CancellationToken.None).Count == 1, "Missed completed tool call");
            foreach (string invalid in new string[] {
                done, done + "data: [DONE]", done + "data: sensitive", done + End(call, call), End(call, call),
                done + Frame(Json.Obj("type", "error", "message", "sensitive")), done + Frame(Json.Obj("type", "response.failed")),
                done + Frame(Json.Obj("type", "response.incomplete")), done + terminal.Replace("{}", "{\"status\":\"failed\"}"),
                Item("added", 0, call) + End(call), Item("done", 1, call) + End(), End(Call("a", "hold", "{")),
                End(Call("a", "hold", "[]")), End(Call("", "hold", "{}")), End(Call("a", "", "{}")), End(),
                End(Json.Obj("type", "message", "role", "developer", "content", "sensitive"), call),
                End(Json.Obj("type", "reasoning", "id", "rs_1"), call), End(Json.Obj("type", "additional_tools"), call)
            }) Reject(delegate { CodexApi.Parse(invalid, CancellationToken.None); });
            try { CodexApi.Parse(done + terminal, new CancellationToken(true)); }
            catch (OperationCanceledException) { return; }
            throw new Exception("Ignored cancellation");
        }

        public static void Run()
        {
            Headers();
            Pool();
            Continuation();
            Streams();
        }
    }
}
