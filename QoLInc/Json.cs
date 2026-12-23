using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QoLInc
{
    // The game ships neither System.Text.Json nor a general-purpose JSON DOM.
    // Keep numbers numeric and reject ambiguous input, particularly tool arguments.
    internal sealed class Json
    {
        private readonly string source;
        private int at;
        private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        private Json(string text) { source = text; }

        public static Map Obj(params object[] pairs)
        {
            Map result = new Map();
            for (int i = 0; i < pairs.Length; i += 2) result.Add((string)pairs[i], pairs[i + 1]);
            return result;
        }

        public static string Text(Map obj, string key)
        {
            object value;
            return obj != null && obj.TryGetValue(key, out value) ? value as string : null;
        }

        public static string Write(object value)
        {
            StringBuilder output = new StringBuilder();
            Append(output, value);
            return output.ToString();
        }

        private static void Append(StringBuilder output, object value)
        {
            if (value == null) output.Append("null");
            else if (value is bool) output.Append((bool)value ? "true" : "false");
            else if (value is string)
            {
                string text = (string)value;
                Utf8.GetByteCount(text);
                output.Append('"');
                foreach (char c in text)
                {
                    if (c < 32) output.Append("\\u").Append(((int)c).ToString("x4", Culture));
                    else
                    {
                        if (c == '"' || c == '\\') output.Append('\\');
                        output.Append(c);
                    }
                }
                output.Append('"');
            }
            else if (value is IEnumerable)
            {
                IDictionary dict = value as IDictionary;
                output.Append(dict == null ? '[' : '{');
                bool first = true;
                foreach (object item in dict == null ? (IEnumerable)value : dict.Keys)
                {
                    if (!first) output.Append(',');
                    first = false;
                    if (dict != null)
                    {
                        Append(output, (string)item);
                        output.Append(':');
                    }
                    Append(output, dict == null ? item : dict[item]);
                }
                output.Append(dict == null ? ']' : '}');
            }
            else if (value is double || value is float)
            {
                double d = Convert.ToDouble(value, Culture);
                if (Double.IsInfinity(d) || Double.IsNaN(d)) throw new FormatException();
                output.Append(((IFormattable)value).ToString("R", Culture));
            }
            else if (value is int || value is uint || value is long || value is ulong || value is decimal)
                output.Append(Convert.ToString(value, Culture));
            else throw new FormatException();
        }

        public static object Read(string json)
        {
            Json reader = new Json(json);
            object result = reader.Value(0);
            reader.Space();
            if (reader.at != json.Length) throw new FormatException();
            return result;
        }

        private char Peek() { return at < source.Length ? source[at] : '\0'; }
        private void Space() { while (" \r\n\t".IndexOf(Peek()) >= 0) at++; }
        private bool Take(char c) { if (Peek() != c) return false; at++; return true; }
        private void Need(char c) { if (!Take(c)) throw new FormatException(); }

        private string Quoted()
        {
            Need('"');
            StringBuilder text = new StringBuilder();
            while (!Take('"'))
            {
                if (Peek() < 32) throw new FormatException();
                if (!Take('\\')) text.Append(source[at++]);
                else if (Take('u'))
                {
                    int code = 0;
                    for (int i = 0; i < 4; i++)
                    {
                        int n = "0123456789abcdef".IndexOf(Char.ToLowerInvariant(Peek()));
                        if (n < 0) throw new FormatException();
                        code = code * 16 + n;
                        at++;
                    }
                    text.Append((char)code);
                }
                else
                {
                    int index = "\"\\/bfnrt".IndexOf(Peek());
                    if (index < 0) throw new FormatException();
                    text.Append("\"\\/\b\f\n\r\t"[index]);
                    at++;
                }
            }
            string result = text.ToString();
            Utf8.GetByteCount(result);
            return result;
        }

        private void Digits()
        {
            int start = at;
            while (Peek() >= '0' && Peek() <= '9') at++;
            if (at == start) throw new FormatException();
        }

        private object Value(int depth)
        {
            if (depth > 64) throw new FormatException();
            Space();
            if (Peek() == '"') return Quoted();
            if (Take('{'))
            {
                Map obj = new Map();
                Space();
                if (!Take('}'))
                {
                    do
                    {
                        Space();
                        string key = Quoted();
                        if (obj.ContainsKey(key)) throw new FormatException();
                        Space(); Need(':');
                        obj.Add(key, Value(depth + 1));
                        Space();
                    } while (Take(','));
                    Need('}');
                }
                return obj;
            }
            if (Take('['))
            {
                List<object> array = new List<object>();
                Space();
                if (!Take(']'))
                {
                    do { array.Add(Value(depth + 1)); Space(); } while (Take(','));
                    Need(']');
                }
                return array;
            }
            if (Take('n')) { Need('u'); Need('l'); Need('l'); return null; }
            if (Take('t')) { Need('r'); Need('u'); Need('e'); return true; }
            if (Take('f')) { Need('a'); Need('l'); Need('s'); Need('e'); return false; }
            int start = at;
            Take('-');
            if (!Take('0')) Digits();
            if (Take('.')) Digits();
            if (Take('e') || Take('E')) { if (!Take('+')) Take('-'); Digits(); }
            string token = source.Substring(start, at - start);
            long integer;
            if (Int64.TryParse(token, NumberStyles.Integer, Culture, out integer)) return integer;
            double number;
            if (!Double.TryParse(token, NumberStyles.Float, Culture, out number) || Double.IsInfinity(number)) throw new FormatException();
            return number;
        }
    }
}
