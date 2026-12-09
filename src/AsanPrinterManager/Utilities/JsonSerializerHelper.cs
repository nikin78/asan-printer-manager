using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Web.Script.Serialization;

namespace AsanPrinterManager.Utilities
{
    /// <summary>
    /// Zero-NuGet JSON serializer/deserializer backed by .NET Framework 4.8 System.Web.Extensions.
    /// Guarantees single-file WinExe deployment with 0 external runtime DLLs.
    /// </summary>
    public static class JsonSerializerHelper
    {
        private const int DefaultMaxJsonLength = 67108864; // 64 MB

        public static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = DefaultMaxJsonLength;
            serializer.RecursionLimit = 64;
            return serializer;
        }

        public static string Serialize(object value, bool prettyPrint)
        {
            JavaScriptSerializer serializer = CreateSerializer();
            string raw = serializer.Serialize(value);
            if (!prettyPrint || string.IsNullOrEmpty(raw))
            {
                return raw;
            }
            return FormatPrettyJson(raw);
        }

        public static T Deserialize<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return default(T);
            }
            string clean = StripUtf8Bom(json);
            JavaScriptSerializer serializer = CreateSerializer();
            return serializer.Deserialize<T>(clean);
        }

        public static IDictionary<string, object> DeserializeObjectGraph(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            }
            string clean = StripUtf8Bom(json);
            JavaScriptSerializer serializer = CreateSerializer();
            object parsed = serializer.DeserializeObject(clean);
            Dictionary<string, object> dict = parsed as Dictionary<string, object>;
            if (dict == null)
            {
                return new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            }
            return ToCaseInsensitiveDictionary(dict);
        }

        public static IDictionary<string, object> ToCaseInsensitiveDictionary(IDictionary<string, object> source)
        {
            Dictionary<string, object> result = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            if (source == null)
            {
                return result;
            }
            foreach (KeyValuePair<string, object> kv in source)
            {
                result[kv.Key] = NormalizeGraphNode(kv.Value);
            }
            return result;
        }

        private static object NormalizeGraphNode(object node)
        {
            Dictionary<string, object> subDict = node as Dictionary<string, object>;
            if (subDict != null)
            {
                return ToCaseInsensitiveDictionary(subDict);
            }

            object[] objArr = node as object[];
            if (objArr != null)
            {
                object[] copy = new object[objArr.Length];
                for (int i = 0; i < objArr.Length; i++)
                {
                    copy[i] = NormalizeGraphNode(objArr[i]);
                }
                return copy;
            }

            ArrayList arrList = node as ArrayList;
            if (arrList != null)
            {
                object[] copy = new object[arrList.Count];
                for (int i = 0; i < arrList.Count; i++)
                {
                    copy[i] = NormalizeGraphNode(arrList[i]);
                }
                return copy;
            }

            return node;
        }

        public static string StripUtf8Bom(string text)
        {
            if (!string.IsNullOrEmpty(text) && text[0] == '\uFEFF')
            {
                return text.Substring(1);
            }
            return text;
        }

        public static string GetString(IDictionary<string, object> dict, string key, string defaultValue)
        {
            if (dict == null || string.IsNullOrEmpty(key))
            {
                return defaultValue;
            }
            object val;
            if (!dict.TryGetValue(key, out val) || val == null)
            {
                return defaultValue;
            }
            return Convert.ToString(val);
        }

        public static bool GetBool(IDictionary<string, object> dict, string key, bool defaultValue)
        {
            if (dict == null || string.IsNullOrEmpty(key))
            {
                return defaultValue;
            }
            object val;
            if (!dict.TryGetValue(key, out val) || val == null)
            {
                return defaultValue;
            }
            if (val is bool)
            {
                return (bool)val;
            }
            bool parsed;
            if (bool.TryParse(Convert.ToString(val), out parsed))
            {
                return parsed;
            }
            int intVal;
            if (int.TryParse(Convert.ToString(val), out intVal))
            {
                return intVal != 0;
            }
            return defaultValue;
        }

        public static int GetInt(IDictionary<string, object> dict, string key, int defaultValue)
        {
            if (dict == null || string.IsNullOrEmpty(key))
            {
                return defaultValue;
            }
            object val;
            if (!dict.TryGetValue(key, out val) || val == null)
            {
                return defaultValue;
            }
            if (val is int)
            {
                return (int)val;
            }
            int parsed;
            if (int.TryParse(Convert.ToString(val), out parsed))
            {
                return parsed;
            }
            return defaultValue;
        }

        public static List<string> GetStringList(IDictionary<string, object> dict, string key)
        {
            List<string> list = new List<string>();
            if (dict == null || string.IsNullOrEmpty(key))
            {
                return list;
            }
            object val;
            if (!dict.TryGetValue(key, out val) || val == null)
            {
                return list;
            }

            IEnumerable enumerable = val as IEnumerable;
            if (enumerable != null && !(val is string))
            {
                foreach (object item in enumerable)
                {
                    if (item != null)
                    {
                        string s = Convert.ToString(item);
                        if (!string.IsNullOrWhiteSpace(s))
                        {
                            list.Add(s.Trim());
                        }
                    }
                }
            }
            return list;
        }

        public static List<IDictionary<string, object>> GetObjectList(IDictionary<string, object> dict, string key)
        {
            List<IDictionary<string, object>> list = new List<IDictionary<string, object>>();
            if (dict == null || string.IsNullOrEmpty(key))
            {
                return list;
            }
            object val;
            if (!dict.TryGetValue(key, out val) || val == null)
            {
                return list;
            }

            IEnumerable enumerable = val as IEnumerable;
            if (enumerable != null && !(val is string))
            {
                foreach (object item in enumerable)
                {
                    IDictionary<string, object> sub = item as IDictionary<string, object>;
                    if (sub != null)
                    {
                        list.Add(sub);
                    }
                }
            }
            return list;
        }

        private static string FormatPrettyJson(string json)
        {
            StringBuilder sb = new StringBuilder(json.Length + 256);
            int indent = 0;
            bool inQuotes = false;
            bool escaped = false;

            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (escaped)
                {
                    sb.Append(ch);
                    escaped = false;
                    continue;
                }
                if (ch == '\\' && inQuotes)
                {
                    sb.Append(ch);
                    escaped = true;
                    continue;
                }
                if (ch == '"')
                {
                    inQuotes = !inQuotes;
                    sb.Append(ch);
                    continue;
                }
                if (inQuotes)
                {
                    sb.Append(ch);
                    continue;
                }

                switch (ch)
                {
                    case '{':
                    case '[':
                        sb.Append(ch);
                        if (i + 1 < json.Length && (json[i + 1] == '}' || json[i + 1] == ']'))
                        {
                            break;
                        }
                        indent++;
                        sb.Append("\r\n");
                        AppendIndent(sb, indent);
                        break;
                    case '}':
                    case ']':
                        if (i > 0 && (json[i - 1] == '{' || json[i - 1] == '['))
                        {
                            sb.Append(ch);
                            break;
                        }
                        indent = Math.Max(0, indent - 1);
                        sb.Append("\r\n");
                        AppendIndent(sb, indent);
                        sb.Append(ch);
                        break;
                    case ',':
                        sb.Append(ch);
                        sb.Append("\r\n");
                        AppendIndent(sb, indent);
                        break;
                    case ':':
                        sb.Append(": ");
                        break;
                    default:
                        if (!char.IsWhiteSpace(ch))
                        {
                            sb.Append(ch);
                        }
                        break;
                }
            }
            return sb.ToString();
        }

        private static void AppendIndent(StringBuilder sb, int level)
        {
            for (int i = 0; i < level; i++)
            {
                sb.Append("  ");
            }
        }
    }
}
