using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace AsanPrinterManager.Utilities
{
    public static class NetworkAddressHelper
    {
        private static readonly Regex UrlIpv4Regex = new Regex(
            @"https?://(\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3})(?:[:/\s]|$)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex StandaloneIpv4Regex = new Regex(
            @"(?<![\d\.vV])(\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3})(?![\d\.])",
            RegexOptions.Compiled);

        private static readonly Regex UncShareRegex = new Regex(
            @"^\\\\([^\\/\s]+)\\([^\\/\r\n]+)\\?$",
            RegexOptions.Compiled);

        private static readonly Regex WsdAllowKeyRegex = new Regex(
            @"(IPAddress|XAddrs|LocationInfo|Address|Host|Uri|Endpoint|PnpX)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex WsdDenyKeyRegex = new Regex(
            @"(DriverVersion|DriverDate|Version|HardwareID|CompatibleIDs|InfPath|DriverInf|ClassGuid|MatchingDeviceId)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsUsableIPv4(string ipText)
        {
            if (string.IsNullOrWhiteSpace(ipText))
            {
                return false;
            }
            string trimmed = ipText.Trim();
            string[] octets = trimmed.Split('.');
            if (octets.Length != 4)
            {
                return false;
            }
            IPAddress parsed;
            if (!IPAddress.TryParse(trimmed, out parsed))
            {
                return false;
            }
            if (parsed.AddressFamily != AddressFamily.InterNetwork)
            {
                return false;
            }
            byte[] b = parsed.GetAddressBytes();
            if (b[0] == 0 || b[0] == 127 || b[0] >= 224)
            {
                return false;
            }
            if (b[0] == 169 && b[1] == 254)
            {
                return false;
            }
            return true;
        }

        public static string ExtractFirstUsableIPv4(string text, bool urlOnly)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            MatchCollection urlMatches = UrlIpv4Regex.Matches(text);
            for (int i = 0; i < urlMatches.Count; i++)
            {
                string cand = urlMatches[i].Groups[1].Value;
                if (IsUsableIPv4(cand))
                {
                    return cand;
                }
            }
            if (urlOnly)
            {
                return null;
            }

            MatchCollection rawMatches = StandaloneIpv4Regex.Matches(text);
            for (int i = 0; i < rawMatches.Count; i++)
            {
                string cand = rawMatches[i].Groups[1].Value;
                if (IsUsableIPv4(cand))
                {
                    return cand;
                }
            }
            return null;
        }

        public static bool TryParseUncShare(string text, out string host, out string shareName)
        {
            host = null;
            shareName = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }
            Match m = UncShareRegex.Match(text.Trim());
            if (!m.Success)
            {
                return false;
            }
            host = m.Groups[1].Value.Trim();
            shareName = m.Groups[2].Value.Trim().TrimEnd('\\');
            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(shareName))
            {
                return false;
            }
            return true;
        }

        public static string ExtractIpFromWsdProperties(IDictionary<string, string> properties)
        {
            if (properties == null || properties.Count == 0)
            {
                return null;
            }
            foreach (KeyValuePair<string, string> kv in properties)
            {
                string key = kv.Key ?? string.Empty;
                string val = kv.Value ?? string.Empty;
                if (string.IsNullOrWhiteSpace(val) || WsdDenyKeyRegex.IsMatch(key))
                {
                    continue;
                }

                if (WsdAllowKeyRegex.IsMatch(key))
                {
                    string ip = ExtractFirstUsableIPv4(val, false);
                    if (!string.IsNullOrEmpty(ip))
                    {
                        return ip;
                    }
                }
                else if (val.IndexOf("http://", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         val.IndexOf("https://", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string ip = ExtractFirstUsableIPv4(val, true);
                    if (!string.IsNullOrEmpty(ip))
                    {
                        return ip;
                    }
                }
            }
            return null;
        }

        public static string ExtractUncFromWsdProperties(IDictionary<string, string> properties)
        {
            if (properties == null || properties.Count == 0)
            {
                return null;
            }
            foreach (KeyValuePair<string, string> kv in properties)
            {
                string val = kv.Value ?? string.Empty;
                if (val.StartsWith(@"\\", StringComparison.Ordinal))
                {
                    string host;
                    string share;
                    if (TryParseUncShare(val, out host, out share))
                    {
                        return string.Format(@"\\{0}\{1}", host, share);
                    }
                }
            }
            return null;
        }

        public static string SanitizePathToken(string raw, string fallback)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return fallback;
            }

            char[] invalidChars = Path.GetInvalidFileNameChars();
            HashSet<char> invalidSet = new HashSet<char>(invalidChars);
            StringBuilder sb = new StringBuilder(raw.Length);
            bool prevUnderscore = false;

            string trimmed = raw.Trim();
            for (int i = 0; i < trimmed.Length; i++)
            {
                char ch = trimmed[i];
                bool bad = invalidSet.Contains(ch) || char.IsControl(ch) || char.IsWhiteSpace(ch);
                if (bad)
                {
                    if (!prevUnderscore)
                    {
                        sb.Append('_');
                        prevUnderscore = true;
                    }
                }
                else
                {
                    sb.Append(ch);
                    prevUnderscore = (ch == '_');
                }
            }

            string cleaned = sb.ToString().Trim(' ', '.', '_');
            if (string.IsNullOrEmpty(cleaned))
            {
                return fallback;
            }
            return cleaned;
        }

        /// <summary>
        /// Builds the local top-sorted backup package folder name:
        /// @프린터백업_{PC명}_{IP}_{YYYYMMDD_HHMM}
        /// </summary>
        public static string BuildTopSortedBackupFolderName(string pcName, string ipAddress, DateTime timestampLocal)
        {
            string safePc = SanitizePathToken(pcName, "UNKNOWN_PC");
            string safeIp = SanitizePathToken(ipAddress, "NO_IP");
            string stamp = timestampLocal.ToString("yyyyMMdd_HHmm");
            return string.Format("@프린터백업_{0}_{1}_{2}", safePc, safeIp, stamp);
        }
    }
}
