using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QoLInc
{
    // Only fixed, public diagnostics can cross from the provider to Activity.
    internal sealed class CodexFault : Exception
    {
        public readonly int Status;
        public CodexFault(string message) : this(message, 0) { }
        public CodexFault(string message, int status) : base(message) { Status = status; }
    }

    internal delegate List<Map> CompleteTurn(string instructions, List<object> input, List<object> tools, CancellationToken cancel);

    internal static class CodexHttp
    {
        public const int ConcurrentExecutives = 12;
        public const string Responses = "https://chatgpt.com/backend-api/codex/responses";

        internal static void ConfigurePool(HttpWebRequest request)
        {
            // Mono defaults to two connections per host. Never change the game-wide
            // default, the OAuth host, a shared proxy, or a higher existing limit.
            if (request.RequestUri.AbsoluteUri != Responses) return;
            ServicePoint pool = request.ServicePoint;
            if (pool.Address.Authority == request.RequestUri.Authority && pool.ConnectionLimit < ConcurrentExecutives)
                pool.ConnectionLimit = ConcurrentExecutives;
        }

        private static CodexFault Failure(int status)
        {
            string reason = status == 401 ? "Sign in again" : status == 403 ? "ChatGPT access denied" :
                status == 429 ? "ChatGPT usage limit" : status == 0 ? "Could not reach ChatGPT" : "ChatGPT HTTP " + status;
            return new CodexFault(reason, status);
        }

        public static string Post(string url, string contentType, string body, Map headers, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            if (url != "https://auth.openai.com/oauth/token" && url != Responses)
                throw new CodexFault("Invalid ChatGPT endpoint");
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            ConfigurePool(request);
            request.Method = "POST";
            request.AllowAutoRedirect = false;
            request.Timeout = Timeout.Infinite;
            request.ReadWriteTimeout = Timeout.Infinite;
            request.ContentType = contentType;
            request.UserAgent = "QoLInc/SoftwareInc";
            if (headers != null)
                foreach (KeyValuePair<string, object> entry in headers)
                {
                    string key = entry.Key.ToLowerInvariant();
                    if (key == "accept") request.Accept = (string)entry.Value;
                    else if (key == "user-agent") request.UserAgent = (string)entry.Value;
                    else if (key != "content-type") request.Headers[entry.Key] = (string)entry.Value;
                }
            byte[] data = Encoding.UTF8.GetBytes(body);
            request.ContentLength = data.Length;
            try
            {
                using (cancel.Register(request.Abort))
                {
                    cancel.ThrowIfCancellationRequested();
                    using (Stream stream = request.GetRequestStream()) stream.Write(data, 0, data.Length);
                    using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                    {
                        if (response.StatusCode != HttpStatusCode.OK) throw Failure((int)response.StatusCode);
                        using (StreamReader reader = new StreamReader(response.GetResponseStream(), new UTF8Encoding(false, true)))
                        {
                            StringBuilder result = new StringBuilder();
                            char[] buffer = new char[8192];
                            int count;
                            while ((count = reader.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                cancel.ThrowIfCancellationRequested();
                                if (result.Length + count > 16 * 1024 * 1024) throw new CodexFault("Invalid response size");
                                result.Append(buffer, 0, count);
                            }
                            return result.ToString();
                        }
                    }
                }
            }
            catch (WebException e)
            {
                using (HttpWebResponse response = e.Response as HttpWebResponse)
                {
                    cancel.ThrowIfCancellationRequested();
                    throw Failure(response == null ? 0 : (int)response.StatusCode);
                }
            }
        }
    }
}
