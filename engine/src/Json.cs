using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NestOfNET.Engine
{
    /// <summary>
    /// Ordered JSON object with the small amount of typed access the engine needs.
    /// The project targets the C# 5 compiler that ships with .NET Framework 4.8, so
    /// there is no dependency on Newtonsoft.Json or System.Text.Json.
    /// </summary>
    internal sealed class JsonObject : IEnumerable<KeyValuePair<string, object>>
    {
        private readonly List<KeyValuePair<string, object>> _items = new List<KeyValuePair<string, object>>();
        private readonly Dictionary<string, int> _index = new Dictionary<string, int>(StringComparer.Ordinal);

        public int Count { get { return _items.Count; } }

        public object this[string key]
        {
            get
            {
                int position;
                if (_index.TryGetValue(key, out position)) return _items[position].Value;
                return null;
            }
            set
            {
                int position;
                if (_index.TryGetValue(key, out position))
                {
                    _items[position] = new KeyValuePair<string, object>(key, value);
                }
                else
                {
                    _index[key] = _items.Count;
                    _items.Add(new KeyValuePair<string, object>(key, value));
                }
            }
        }

        public bool Has(string key) { return _index.ContainsKey(key); }

        public JsonObject Add(string key, object value)
        {
            this[key] = value;
            return this;
        }

        public JsonObject AddIf(bool condition, string key, object value)
        {
            if (condition) this[key] = value;
            return this;
        }

        public string GetString(string key, string fallback)
        {
            object value = this[key];
            if (value == null) return fallback;
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        public string GetString(string key) { return GetString(key, null); }

        public int GetInt(string key, int fallback)
        {
            object value = this[key];
            if (value == null) return fallback;
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        public long GetLong(string key, long fallback)
        {
            object value = this[key];
            if (value == null) return fallback;
            try { return Convert.ToInt64(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        public double GetDouble(string key, double fallback)
        {
            object value = this[key];
            if (value == null) return fallback;
            try { return Convert.ToDouble(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        public bool GetBool(string key, bool fallback)
        {
            object value = this[key];
            if (value == null) return fallback;
            if (value is bool) return (bool)value;
            string text = Convert.ToString(value, CultureInfo.InvariantCulture);
            return string.Equals(text, "true", StringComparison.OrdinalIgnoreCase) || text == "1";
        }

        public JsonObject GetObject(string key)
        {
            object value = this[key];
            var typed = value as JsonObject;
            if (typed != null) return typed;
            var map = value as IDictionary<string, object>;
            if (map == null) return null;
            var copy = new JsonObject();
            foreach (var pair in map) copy[pair.Key] = pair.Value;
            return copy;
        }

        public List<object> GetArray(string key)
        {
            object value = this[key];
            var list = value as List<object>;
            if (list != null) return list;
            var array = value as object[];
            if (array != null) return new List<object>(array);
            return new List<object>();
        }

        public List<string> GetStrings(string key)
        {
            var result = new List<string>();
            foreach (object item in GetArray(key))
            {
                if (item != null) result.Add(Convert.ToString(item, CultureInfo.InvariantCulture));
            }
            return result;
        }

        public List<int> GetInts(string key)
        {
            var result = new List<int>();
            foreach (object item in GetArray(key))
            {
                try { result.Add(Convert.ToInt32(item, CultureInfo.InvariantCulture)); }
                catch { }
            }
            return result;
        }

        public IEnumerator<KeyValuePair<string, object>> GetEnumerator() { return _items.GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return _items.GetEnumerator(); }

        public override string ToString() { return Json.Serialize(this, false); }
    }

    internal static class Json
    {
        public static string Serialize(object value) { return Serialize(value, false); }

        public static string Serialize(object value, bool indent)
        {
            var builder = new StringBuilder(1024);
            WriteValue(builder, value, indent, 0);
            return builder.ToString();
        }

        private static void WriteValue(StringBuilder builder, object value, bool indent, int depth)
        {
            if (value == null) { builder.Append("null"); return; }
            if (value is string) { WriteString(builder, (string)value); return; }
            if (value is bool) { builder.Append(((bool)value) ? "true" : "false"); return; }
            if (value is int) { builder.Append(((int)value).ToString(CultureInfo.InvariantCulture)); return; }
            if (value is long) { builder.Append(((long)value).ToString(CultureInfo.InvariantCulture)); return; }
            if (value is double)
            {
                double number = (double)value;
                if (double.IsNaN(number) || double.IsInfinity(number)) builder.Append('0');
                else builder.Append(number.ToString("R", CultureInfo.InvariantCulture));
                return;
            }
            if (value is float) { builder.Append(((float)value).ToString("R", CultureInfo.InvariantCulture)); return; }
            if (value is decimal) { builder.Append(((decimal)value).ToString(CultureInfo.InvariantCulture)); return; }

            var jsonObject = value as JsonObject;
            if (jsonObject != null) { WriteObject(builder, jsonObject, indent, depth); return; }

            var dictionary = value as IDictionary<string, object>;
            if (dictionary != null)
            {
                builder.Append('{');
                bool first = true;
                foreach (var pair in dictionary)
                {
                    if (!first) builder.Append(',');
                    first = false;
                    NewLineIndent(builder, indent, depth + 1);
                    WriteString(builder, pair.Key);
                    builder.Append(':');
                    if (indent) builder.Append(' ');
                    WriteValue(builder, pair.Value, indent, depth + 1);
                }
                if (!first) NewLineIndent(builder, indent, depth);
                builder.Append('}');
                return;
            }

            var enumerable = value as IEnumerable;
            if (enumerable != null)
            {
                builder.Append('[');
                bool first = true;
                foreach (object item in enumerable)
                {
                    if (!first) builder.Append(',');
                    first = false;
                    NewLineIndent(builder, indent, depth + 1);
                    WriteValue(builder, item, indent, depth + 1);
                }
                if (!first) NewLineIndent(builder, indent, depth);
                builder.Append(']');
                return;
            }

            WriteString(builder, Convert.ToString(value, CultureInfo.InvariantCulture));
        }

        private static void WriteObject(StringBuilder builder, JsonObject value, bool indent, int depth)
        {
            builder.Append('{');
            bool first = true;
            foreach (var pair in value)
            {
                if (!first) builder.Append(',');
                first = false;
                NewLineIndent(builder, indent, depth + 1);
                WriteString(builder, pair.Key);
                builder.Append(':');
                if (indent) builder.Append(' ');
                WriteValue(builder, pair.Value, indent, depth + 1);
            }
            if (!first) NewLineIndent(builder, indent, depth);
            builder.Append('}');
        }

        private static void NewLineIndent(StringBuilder builder, bool indent, int depth)
        {
            if (!indent) return;
            builder.Append('\n');
            builder.Append(' ', depth * 2);
        }

        private static void WriteString(StringBuilder builder, string value)
        {
            builder.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\b': builder.Append("\\b"); break;
                    case '\f': builder.Append("\\f"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            builder.Append("\\u");
                            builder.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(c);
                        }
                        break;
                }
            }
            builder.Append('"');
        }

        public static object Parse(string text)
        {
            if (text == null) throw new ArgumentNullException("text");
            var parser = new Parser(text);
            object value = parser.ParseValue();
            parser.SkipWhitespace();
            if (!parser.AtEnd) throw new FormatException("JSON sonunda beklenmeyen veri");
            return value;
        }

        public static JsonObject ParseObject(string text)
        {
            var value = Parse(text) as JsonObject;
            if (value == null) throw new FormatException("JSON kok nesnesi bekleniyordu");
            return value;
        }

        public static JsonObject TryParseObject(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            try { return ParseObject(text); }
            catch { return null; }
        }

        /// <summary>Parses a top-level JSON array of objects; null when the shape differs.</summary>
        public static JsonObject[] TryParseArray(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            try
            {
                var list = Parse(text) as List<object>;
                if (list == null) return null;
                var rows = new JsonObject[list.Count];
                for (int i = 0; i < list.Count; i++)
                {
                    rows[i] = list[i] as JsonObject;
                    if (rows[i] == null) return null;
                }
                return rows;
            }
            catch { return null; }
        }

        public static JsonObject ReadFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                return ParseObject(File.ReadAllText(path, Encoding.UTF8));
            }
            catch { return null; }
        }

        public static void WriteFile(string path, object value, bool indent = true)
        {
            WriteFileAtomic(path, value, indent);
        }

        public static void WriteFileAtomic(string path, object value, bool indent = true)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            string temp = path + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            try
            {
                File.WriteAllText(temp, Serialize(value, indent), new UTF8Encoding(false));
                if (!File.Exists(path))
                {
                    File.Move(temp, path);
                }
                else
                {
                    try
                    {
                        File.Replace(temp, path, null);
                    }
                    catch
                    {
                        try { File.Delete(path); } catch { }
                        File.Move(temp, path);
                    }
                }
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
        }

        private sealed class Parser
        {
            private readonly string _text;
            private int _position;

            public Parser(string text) { _text = text; _position = 0; }

            public bool AtEnd { get { return _position >= _text.Length; } }

            public void SkipWhitespace()
            {
                while (_position < _text.Length)
                {
                    char c = _text[_position];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n') _position++;
                    else break;
                }
            }

            public object ParseValue()
            {
                SkipWhitespace();
                if (AtEnd) throw new FormatException("JSON beklenmedik son");
                char c = _text[_position];
                if (c == '{') return ParseObject();
                if (c == '[') return ParseArray();
                if (c == '"') return ParseString();
                if (c == 't') { Expect("true"); return true; }
                if (c == 'f') { Expect("false"); return false; }
                if (c == 'n') { Expect("null"); return null; }
                return ParseNumber();
            }

            private JsonObject ParseObject()
            {
                var result = new JsonObject();
                _position++; // {
                SkipWhitespace();
                if (!AtEnd && _text[_position] == '}') { _position++; return result; }
                while (true)
                {
                    SkipWhitespace();
                    string key = ParseString();
                    SkipWhitespace();
                    if (AtEnd || _text[_position] != ':') throw new FormatException("JSON ':' bekleniyordu");
                    _position++;
                    result[key] = ParseValue();
                    SkipWhitespace();
                    if (AtEnd) throw new FormatException("JSON '}' bekleniyordu");
                    if (_text[_position] == ',') { _position++; continue; }
                    if (_text[_position] == '}') { _position++; break; }
                    throw new FormatException("JSON ',' veya '}' bekleniyordu");
                }
                return result;
            }

            private List<object> ParseArray()
            {
                var result = new List<object>();
                _position++; // [
                SkipWhitespace();
                if (!AtEnd && _text[_position] == ']') { _position++; return result; }
                while (true)
                {
                    result.Add(ParseValue());
                    SkipWhitespace();
                    if (AtEnd) throw new FormatException("JSON ']' bekleniyordu");
                    if (_text[_position] == ',') { _position++; continue; }
                    if (_text[_position] == ']') { _position++; break; }
                    throw new FormatException("JSON ',' veya ']' bekleniyordu");
                }
                return result;
            }

            private string ParseString()
            {
                if (AtEnd || _text[_position] != '"') throw new FormatException("JSON dize bekleniyordu");
                _position++;
                var builder = new StringBuilder();
                while (_position < _text.Length)
                {
                    char c = _text[_position++];
                    if (c == '"') return builder.ToString();
                    if (c != '\\') { builder.Append(c); continue; }
                    if (AtEnd) throw new FormatException("JSON kacis dizisi yarim");
                    char escape = _text[_position++];
                    switch (escape)
                    {
                        case '"': builder.Append('"'); break;
                        case '\\': builder.Append('\\'); break;
                        case '/': builder.Append('/'); break;
                        case 'b': builder.Append('\b'); break;
                        case 'f': builder.Append('\f'); break;
                        case 'n': builder.Append('\n'); break;
                        case 'r': builder.Append('\r'); break;
                        case 't': builder.Append('\t'); break;
                        case 'u':
                            if (_position + 4 > _text.Length) throw new FormatException("JSON \\u eksik");
                            string hex = _text.Substring(_position, 4);
                            _position += 4;
                            builder.Append((char)int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            break;
                        default: throw new FormatException("JSON gecersiz kacis: \\" + escape);
                    }
                }
                throw new FormatException("JSON dize kapanmadi");
            }

            private object ParseNumber()
            {
                int start = _position;
                while (_position < _text.Length)
                {
                    char c = _text[_position];
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E') _position++;
                    else break;
                }
                string token = _text.Substring(start, _position - start);
                long integer;
                if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out integer))
                {
                    if (integer >= int.MinValue && integer <= int.MaxValue) return (int)integer;
                    return integer;
                }
                double number;
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return number;
                throw new FormatException("JSON gecersiz sayi: " + token);
            }

            private void Expect(string token)
            {
                if (_position + token.Length > _text.Length ||
                    string.CompareOrdinal(_text, _position, token, 0, token.Length) != 0)
                    throw new FormatException("JSON '" + token + "' bekleniyordu");
                _position += token.Length;
            }
        }
    }
}
