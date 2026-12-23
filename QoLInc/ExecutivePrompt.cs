using System.Collections.Generic;
using System.IO;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QoLInc
{
    // The DLL and offline rehearsals share authored copy. Saved strings may
    // select a paragraph, but never become developer instructions themselves.
    internal static class ExecutivePrompt
    {
        private static readonly Map Copy = Load();

        private static Map Load()
        {
            using (Stream stream = typeof(ExecutivePrompt).Assembly.GetManifestResourceStream("QoLInc.ExecutivePrompt.json"))
            using (StreamReader reader = new StreamReader(stream))
                return (Map)Json.Read(reader.ReadToEnd());
        }

        public static string Compose(IEnumerable<object> traits)
        {
            Map profiles = (Map)Copy["traits"];
            List<string> paragraphs = new List<string>();
            HashSet<string> seen = new HashSet<string>();
            foreach (object value in traits)
            {
                string key = value as string;
                if (key == null || !profiles.ContainsKey(key) || !seen.Add(key)) continue;
                paragraphs.Add(key + " — " + (string)profiles[key]);
            }
            paragraphs.Add((string)Copy["meeting"]);
            paragraphs.Add((string)Copy["facts"]);
            paragraphs.Add((string)Copy["native"]);
            paragraphs.Add((string)Copy["challenge"]);
            return string.Join("\n\n", paragraphs.ToArray());
        }
    }
}
