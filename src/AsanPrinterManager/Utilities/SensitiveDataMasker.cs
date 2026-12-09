using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace AsanPrinterManager.Utilities
{
    /// <summary>
    /// Redacts passwords (raw and JSON-escaped), Machine SIDs, and inline credential tokens
    /// before writing automatic bug reports or diagnostic logs.
    /// </summary>
    public static class SensitiveDataMasker
    {
        private static readonly Regex MachineSidRegex = new Regex(
            @"S-1-5-21-\d+-\d+-\d+(?:-\d+)?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex InlinePasswordKeyValueRegex = new Regex(
            @"(?i)(\b(?:password|passwd|pwd|secret)\s*[:=]\s*)(""[^""]*""|'[^']*'|[^\s,;]+)",
            RegexOptions.Compiled);

        public static string Mask(string text, IEnumerable<string> knownSecrets)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            string masked = text;
            List<string> expanded = BuildExpandedSecrets(knownSecrets);
            for (int i = 0; i < expanded.Count; i++)
            {
                string secret = expanded[i];
                masked = Regex.Replace(masked, Regex.Escape(secret), "[REDACTED]", RegexOptions.CultureInvariant);
            }

            masked = MachineSidRegex.Replace(masked, "S-1-5-21-[REDACTED-SID]");
            masked = InlinePasswordKeyValueRegex.Replace(masked, "$1[REDACTED]");
            return masked;
        }

        private static List<string> BuildExpandedSecrets(IEnumerable<string> knownSecrets)
        {
            List<string> list = new List<string>();
            if (knownSecrets == null)
            {
                return list;
            }

            foreach (string raw in knownSecrets)
            {
                if (string.IsNullOrWhiteSpace(raw) || raw.Length < 3)
                {
                    continue;
                }
                AddUnique(list, raw);

                string jsonEscaped = raw
                    .Replace("\\", "\\\\")
                    .Replace("\"", "\\\"")
                    .Replace("&", "\\u0026")
                    .Replace("'", "\\u0027")
                    .Replace("<", "\\u003c")
                    .Replace(">", "\\u003e");
                if (jsonEscaped.Length >= 3)
                {
                    AddUnique(list, jsonEscaped);
                }
            }

            list.Sort(delegate(string a, string b)
            {
                return b.Length.CompareTo(a.Length);
            });
            return list;
        }

        private static void AddUnique(List<string> list, string item)
        {
            if (!list.Contains(item))
            {
                list.Add(item);
            }
        }
    }
}
