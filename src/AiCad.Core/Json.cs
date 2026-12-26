using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AiCad.Core
{
    public enum JsonKind { Null, Bool, Number, String, Array, Object }

    /// <summary>Small dependency-free JSON value used for the entity dump, the per-file
    /// convention sidecar and the analysis result. Kept inside Core so the same code runs
    /// in the CLI, in tests and inside AutoCAD (net48 / net8-windows) with no NuGet packages.</summary>
    public sealed class JsonValue
    {
        public JsonKind Kind { get; private set; }
        private bool _bool;
        private double _num;
        private string _str;
        private List<JsonValue> _arr;
        private Dictionary<string, JsonValue> _obj;

        public static JsonValue NewNull() { return new JsonValue { Kind = JsonKind.Null }; }
        public static JsonValue From(bool v) { return new JsonValue { Kind = JsonKind.Bool, _bool = v }; }
        public static JsonValue From(double v) { return new JsonValue { Kind = JsonKind.Number, _num = v }; }
        public static JsonValue From(string v) { return new JsonValue { Kind = JsonKind.String, _str = v ?? "" }; }
        public static JsonValue NewArray() { return new JsonValue { Kind = JsonKind.Array, _arr = new List<JsonValue>() }; }
        public static JsonValue NewObject() { return new JsonValue { Kind = JsonKind.Object, _obj = new Dictionary<string, JsonValue>(StringComparer.Ordinal) }; }

        public static implicit operator JsonValue(string s) { return From(s); }
        public static implicit operator JsonValue(double d) { return From(d); }
        public static implicit operator JsonValue(int i) { return From((double)i); }
        public static implicit operator JsonValue(bool b) { return From(b); }

        public JsonValue Add(JsonValue v)
        {
            if (_arr == null) throw new InvalidOperationException("json value is not an array");
            _arr.Add(v ?? NewNull());
            return this;
        }

        public JsonValue Set(string key, JsonValue v)
        {
            if (_obj == null) throw new InvalidOperationException("json value is not an object");
            _obj[key] = v ?? NewNull();
            return this;
        }

        public JsonValue this[string key]
        {
            get
            {
                JsonValue v;
                if (_obj != null && _obj.TryGetValue(key, out v) && v != null) return v;
                return NewNull();
            }
        }

        public bool Has(string key) { return _obj != null && _obj.ContainsKey(key); }
        public int Count { get { if (_arr != null) return _arr.Count; if (_obj != null) return _obj.Count; return 0; } }
        public List<JsonValue> Items { get { return _arr ?? new List<JsonValue>(); } }
        public IEnumerable<KeyValuePair<string, JsonValue>> Props { get { return (IEnumerable<KeyValuePair<string, JsonValue>>)_obj ?? new List<KeyValuePair<string, JsonValue>>(); } }

        public string AsString(string def = "")
        {
            if (Kind == JsonKind.String) return _str;
            if (Kind == JsonKind.Number) return _num.ToString("R", CultureInfo.InvariantCulture);
            if (Kind == JsonKind.Bool) return _bool ? "true" : "false";
            return def;
        }

        public double AsDouble(double def = 0)
        {
            if (Kind == JsonKind.Number) return _num;
            if (Kind == JsonKind.String)
            {
                double d;
                if (double.TryParse(_str, NumberStyles.Any, CultureInfo.InvariantCulture, out d)) return d;
            }
            return def;
        }

        public bool AsBool(bool def = false) { return Kind == JsonKind.Bool ? _bool : def; }

        public string ToJson(bool indent = true)
        {
            var sb = new StringBuilder();
            Write(sb, indent, 0);
            return sb.ToString();
        }

        private void Write(StringBuilder sb, bool indent, int depth)
        {
            switch (Kind)
            {
                case JsonKind.Null: sb.Append("null"); break;
                case JsonKind.Bool: sb.Append(_bool ? "true" : "false"); break;
                case JsonKind.Number:
                    if (double.IsNaN(_num) || double.IsInfinity(_num)) sb.Append("0");
                    else if (_num == Math.Floor(_num) && Math.Abs(_num) < 1e15) sb.Append(((long)_num).ToString(CultureInfo.InvariantCulture));
                    else sb.Append(_num.ToString("R", CultureInfo.InvariantCulture));
                    break;
                case JsonKind.String: WriteString(sb, _str); break;
                case JsonKind.Array:
                    if (_arr.Count == 0) { sb.Append("[]"); break; }
                    sb.Append('[');
                    for (int i = 0; i < _arr.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        if (indent) { sb.Append('\n'); sb.Append(' ', (depth + 1) * 2); }
                        _arr[i].Write(sb, indent, depth + 1);
                    }
                    if (indent) { sb.Append('\n'); sb.Append(' ', depth * 2); }
                    sb.Append(']');
                    break;
                case JsonKind.Object:
                    if (_obj.Count == 0) { sb.Append("{}"); break; }
                    sb.Append('{');
                    bool first = true;
                    foreach (var kv in _obj)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        if (indent) { sb.Append('\n'); sb.Append(' ', (depth + 1) * 2); }
                        WriteString(sb, kv.Key);
                        sb.Append(':');
                        if (indent) sb.Append(' ');
                        kv.Value.Write(sb, indent, depth + 1);
                    }
                    if (indent) { sb.Append('\n'); sb.Append(' ', depth * 2); }
                    sb.Append('}');
                    break;
            }
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            if (s != null)
            {
                foreach (char c in s)
                {
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            else sb.Append(c);
                            break;
                    }
                }
            }
            sb.Append('"');
        }

        public static JsonValue Parse(string text)
        {
            int i = 0;
            var v = ParseValue(text ?? "", ref i);
            return v;
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
        }

        private static JsonValue ParseValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) return NewNull();
            char c = s[i];
            if (c == '{') return ParseObject(s, ref i);
            if (c == '[') return ParseArray(s, ref i);
            if (c == '"') return From(ParseString(s, ref i));
            if (c == 't') { Expect(s, ref i, "true"); return From(true); }
            if (c == 'f') { Expect(s, ref i, "false"); return From(false); }
            if (c == 'n') { Expect(s, ref i, "null"); return NewNull(); }
            int start = i;
            while (i < s.Length && "-+.eE0123456789".IndexOf(s[i]) >= 0) i++;
            double d;
            if (double.TryParse(s.Substring(start, i - start), NumberStyles.Any, CultureInfo.InvariantCulture, out d)) return From(d);
            return NewNull();
        }

        private static void Expect(string s, ref int i, string token)
        {
            if (string.CompareOrdinal(s, i, token, 0, token.Length) == 0) i += token.Length;
            else i++;
        }

        private static JsonValue ParseObject(string s, ref int i)
        {
            var o = NewObject();
            i++; // {
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) break;
                if (s[i] == '}') { i++; break; }
                if (s[i] == ',') { i++; continue; }
                string key = ParseString(s, ref i);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ':') i++;
                var val = ParseValue(s, ref i);
                o.Set(key, val);
            }
            return o;
        }

        private static JsonValue ParseArray(string s, ref int i)
        {
            var a = NewArray();
            i++; // [
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) break;
                if (s[i] == ']') { i++; break; }
                if (s[i] == ',') { i++; continue; }
                a.Add(ParseValue(s, ref i));
            }
            return a;
        }

        private static string ParseString(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == '"')
            {
                i++;
                var sb = new StringBuilder();
                while (i < s.Length)
                {
                    char c = s[i++];
                    if (c == '"') break;
                    if (c == '\\' && i < s.Length)
                    {
                        char e = s[i++];
                        switch (e)
                        {
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'u':
                                if (i + 4 <= s.Length)
                                {
                                    int code;
                                    if (int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                    {
                                        sb.Append((char)code);
                                        i += 4;
                                    }
                                }
                                break;
                            default: sb.Append(e); break;
                        }
                    }
                    else sb.Append(c);
                }
                return sb.ToString();
            }
            // unquoted key fallback
            int start = i;
            while (i < s.Length && s[i] != ':' && s[i] != ',' && s[i] != '}' && s[i] != '\n') i++;
            return s.Substring(start, i - start).Trim();
        }
    }
}
