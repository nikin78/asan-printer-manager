using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using AsanPrinterManager.Models;

namespace AsanPrinterManager.Services
{
    public sealed class InfDriverCandidate
    {
        public string InfPath { get; set; }
        public string DisplayName { get; set; }
        public string VendorCode { get; set; }
        public int Score { get; set; }

        public InfDriverCandidate()
        {
            InfPath = string.Empty;
            DisplayName = string.Empty;
            VendorCode = string.Empty;
        }
    }

    /// <summary>
    /// Preserves field-proven vendor detection, manufacturer priority screening
    /// (Kyocera -> Samsung -> Other), multi-language INF parsing, and PCL6/KX model-stem scoring.
    /// </summary>
    public static class DriverInfMatcher
    {
        private static readonly Regex MicrosoftInboxGenericRegex = new Regex(
            @"(?i)(Microsoft\s+IPP|Microsoft\s+.*Class\s+Driver|Microsoft\s+Enhanced\s+Point\s+and\s+Print|Generic\s*/\s*Text\s+Only|Point\s+and\s+Print|Class\s+Driver$)",
            RegexOptions.Compiled);

        private static readonly Regex ExcludeScanUtilityFolderRegex = new Regex(
            @"(?i)(스캔유틸|ScannerFileUtility|ScanUtility)",
            RegexOptions.Compiled);

        private static readonly HashSet<string> StopWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "kyocera", "samsung", "driver", "drivers", "printer", "printing", "model", "series",
            "kx", "pcl", "pcl5", "pcl5e", "pcl5c", "pcl6", "pclxl", "ps", "postscript", "xps", "spl",
            "v3", "v4", "type3", "type4", "classic", "package", "packaged", "microsoft", "windows",
            "win10", "win11", "x64", "64bit", "class", "universal", "generic", "for", "sl"
        };

        public static string DetectVendorCode(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return "OTHER";
            }
            if (Regex.IsMatch(text, @"(?i)(Kyocera|교세라|ECOSYS|TASKalfa|\bKX\s+DRIVER\b)"))
            {
                return "KYOCERA";
            }
            if (Regex.IsMatch(text, @"(?i)(Samsung|삼성)"))
            {
                return "SAMSUNG";
            }
            if (Regex.IsMatch(text, @"(?i)(Hewlett-Packard|\bHP\b|LaserJet|OfficeJet)"))
            {
                return "HP";
            }
            if (Regex.IsMatch(text, @"(?i)(Canon|캐논)"))
            {
                return "CANON";
            }
            if (Regex.IsMatch(text, @"(?i)(Epson|엡손)"))
            {
                return "EPSON";
            }
            if (Regex.IsMatch(text, @"(?i)(Brother|브라더)"))
            {
                return "BROTHER";
            }
            if (Regex.IsMatch(text, @"(?i)(Sindoh|신도리코)"))
            {
                return "SINDOH";
            }
            if (Regex.IsMatch(text, @"(?i)(Ricoh|리코|Savin|Lanier)"))
            {
                return "RICOH";
            }
            if (Regex.IsMatch(text, @"(?i)(Xerox|제록스|Fuji\s*Xerox)"))
            {
                return "XEROX";
            }
            if (Regex.IsMatch(text, @"(?i)(Konica|Minolta|코니카)"))
            {
                return "KONICA";
            }
            if (Regex.IsMatch(text, @"(?i)(Zebra|ZDesigner|ZD410|ZD411|ZD420|ZD421|ZT410|ZT411|ZBRN)"))
            {
                return "ZEBRA";
            }
            if (Regex.IsMatch(text, @"(?i)(Bixolon|빅솔론|SLP-TX|TX220|TX-220)"))
            {
                return "BIXOLON";
            }
            if (Regex.IsMatch(text, @"(?i)(Sewoo|세우|SLK-TE|LK-TE)"))
            {
                return "SEWOO";
            }
            if (Regex.IsMatch(text, @"(?i)(SISS|HODOO|SIP-30|IDCOS)"))
            {
                return "SISS";
            }
            return "OTHER";
        }

        public static VendorPriority GetVendorPriority(string printerName, string driverName, string modelHint)
        {
            string combined = string.Format("{0} {1} {2}", driverName, printerName, modelHint);
            string vendor = DetectVendorCode(combined);
            if (string.Equals(vendor, "KYOCERA", StringComparison.OrdinalIgnoreCase))
            {
                return VendorPriority.Kyocera;
            }
            if (string.Equals(vendor, "SAMSUNG", StringComparison.OrdinalIgnoreCase))
            {
                return VendorPriority.Samsung;
            }
            return VendorPriority.Other;
        }

        public static bool IsMicrosoftInboxGenericDriver(string driverName)
        {
            if (string.IsNullOrWhiteSpace(driverName))
            {
                return false;
            }
            return MicrosoftInboxGenericRegex.IsMatch(driverName);
        }

        public static bool IsExcludedDriverFolder(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }
            return ExcludeScanUtilityFolderRegex.IsMatch(path);
        }

        public static IReadOnlyList<string> ParseInfDisplayNames(string infContent)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrWhiteSpace(infContent))
            {
                return result;
            }

            Dictionary<string, string> stringTable = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> stringPriority = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<string> directNames = new List<string>();
            List<string> tokenRefs = new List<string>();

            Regex sectionRegex = new Regex(@"^\s*\[([^\]]+)\]\s*(?:;.*)?$");
            Regex stringsSecRegex = new Regex(@"^(?i)strings(?:\.([0-9a-f]+))?$");
            Regex skipSecRegex = new Regex(@"^(?i)(Version|SourceDisksNames(?:\..+)?|SourceDisksFiles(?:\..+)?|DestinationDirs|ControlFlags|ClassInstall32(?:\..+)?|Manufacturer|DefaultInstall(?:\..+)?)$");
            Regex strAssignRegex = new Regex(@"^\s*([^=;]+?)\s*=\s*""([^""]+)""");
            Regex quotedModelRegex = new Regex(@"^\s*""([^""]+)""\s*=");
            Regex tokenModelRegex = new Regex(@"^\s*%([^%]+)%\s*=");

            string currentSection = string.Empty;
            string[] lines = infContent.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == ';')
                {
                    continue;
                }

                Match secM = sectionRegex.Match(line);
                if (secM.Success)
                {
                    currentSection = secM.Groups[1].Value.Trim();
                    continue;
                }

                Match strSecM = stringsSecRegex.Match(currentSection);
                if (strSecM.Success)
                {
                    string lang = strSecM.Groups[1].Success ? strSecM.Groups[1].Value.ToLowerInvariant() : string.Empty;
                    int prio = 1;
                    if (lang.Length == 0)
                    {
                        prio = 3;
                    }
                    else if (lang == "0412" || lang == "0409")
                    {
                        prio = 2;
                    }

                    Match kvM = strAssignRegex.Match(line);
                    if (kvM.Success)
                    {
                        string k = kvM.Groups[1].Value.Trim().Trim('%');
                        string v = kvM.Groups[2].Value.Trim();
                        if (k.Length > 0 && v.Length > 0)
                        {
                            int prev;
                            if (!stringPriority.TryGetValue(k, out prev) || prio >= prev)
                            {
                                stringTable[k] = v;
                                stringPriority[k] = prio;
                            }
                        }
                    }
                    continue;
                }

                if (skipSecRegex.IsMatch(currentSection))
                {
                    continue;
                }

                Match qm = quotedModelRegex.Match(line);
                if (qm.Success)
                {
                    string v = qm.Groups[1].Value.Trim();
                    if (v.Length > 2 && v[0] == '%' && v[v.Length - 1] == '%')
                    {
                        string tok = v.Substring(1, v.Length - 2).Trim();
                        if (tok.Length > 0 && !ContainsIgnoreCase(tokenRefs, tok))
                        {
                            tokenRefs.Add(tok);
                        }
                    }
                    else if (v.Length > 0 && !ContainsIgnoreCase(directNames, v))
                    {
                        directNames.Add(v);
                    }
                }

                Match tm = tokenModelRegex.Match(line);
                if (tm.Success)
                {
                    string tok = tm.Groups[1].Value.Trim();
                    if (tok.Length > 0 && !ContainsIgnoreCase(tokenRefs, tok))
                    {
                        tokenRefs.Add(tok);
                    }
                }
            }

            for (int i = 0; i < directNames.Count; i++)
            {
                if (!ContainsIgnoreCase(result, directNames[i]))
                {
                    result.Add(directNames[i]);
                }
            }
            for (int i = 0; i < tokenRefs.Count; i++)
            {
                string resolved;
                if (stringTable.TryGetValue(tokenRefs[i], out resolved) && !ContainsIgnoreCase(result, resolved))
                {
                    result.Add(resolved);
                }
            }
            return result;
        }

        public static string MatchBestInstalledDriver(
            string wantedDriverName,
            string printerName,
            string modelHint,
            IEnumerable<string> installedDrivers,
            bool preferPcl6)
        {
            if (installedDrivers == null)
            {
                return null;
            }

            string searchTarget = !string.IsNullOrWhiteSpace(wantedDriverName) && !IsMicrosoftInboxGenericDriver(wantedDriverName)
                ? wantedDriverName
                : (!string.IsNullOrWhiteSpace(modelHint) ? modelHint : printerName);

            string wantedVendor = DetectVendorCode(string.Format("{0} {1} {2}", wantedDriverName, modelHint, printerName));
            if (wantedVendor == "OTHER")
            {
                wantedVendor = null;
            }

            int bestScore = -1;
            string bestName = null;
            foreach (string cand in installedDrivers)
            {
                if (string.IsNullOrWhiteSpace(cand))
                {
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(wantedDriverName) &&
                    !IsMicrosoftInboxGenericDriver(wantedDriverName) &&
                    string.Equals(cand, wantedDriverName, StringComparison.OrdinalIgnoreCase))
                {
                    return cand;
                }

                int score = ScoreCandidateDisplayName(cand, searchTarget, wantedVendor, preferPcl6);
                if (score >= 160 && score > bestScore)
                {
                    bestScore = score;
                    bestName = cand;
                }
            }
            return bestName;
        }

        public static InfDriverCandidate FindBestInfCandidate(
            string wantedDriverName,
            string printerName,
            string modelHint,
            IEnumerable<string> searchDirectories,
            bool preferPcl6)
        {
            if (searchDirectories == null)
            {
                return null;
            }

            string searchTarget = !string.IsNullOrWhiteSpace(wantedDriverName) && !IsMicrosoftInboxGenericDriver(wantedDriverName)
                ? wantedDriverName
                : (!string.IsNullOrWhiteSpace(modelHint) ? modelHint : printerName);

            string wantedVendor = DetectVendorCode(string.Format("{0} {1} {2}", wantedDriverName, modelHint, printerName));
            if (wantedVendor == "OTHER")
            {
                wantedVendor = null;
            }

            InfDriverCandidate best = null;
            foreach (string dir in searchDirectories)
            {
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir) || IsExcludedDriverFolder(dir))
                {
                    continue;
                }

                string[] infFiles;
                try
                {
                    infFiles = Directory.GetFiles(dir, "*.inf", SearchOption.AllDirectories);
                }
                catch
                {
                    continue;
                }

                for (int f = 0; f < infFiles.Length; f++)
                {
                    string infPath = infFiles[f];
                    if (IsExcludedDriverFolder(infPath))
                    {
                        continue;
                    }

                    string text = ReadInfTextSafe(infPath);
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        continue;
                    }

                    IReadOnlyList<string> displayNames = ParseInfDisplayNames(text);
                    for (int d = 0; d < displayNames.Count; d++)
                    {
                        string dn = displayNames[d];
                        int score = ScoreCandidateDisplayName(dn, searchTarget, wantedVendor, preferPcl6);
                        if (score >= 160 && (best == null || score > best.Score))
                        {
                            best = new InfDriverCandidate();
                            best.InfPath = infPath;
                            best.DisplayName = dn;
                            best.VendorCode = DetectVendorCode(dn);
                            best.Score = score;
                        }
                    }
                }
            }
            return best;
        }

        public static int ScoreCandidateDisplayName(string candidateName, string searchTarget, string wantedVendor, bool preferPcl6)
        {
            if (string.IsNullOrWhiteSpace(candidateName) || string.IsNullOrWhiteSpace(searchTarget))
            {
                return -1;
            }
            if (IsMicrosoftInboxGenericDriver(candidateName))
            {
                return -1;
            }

            string candVendor = DetectVendorCode(candidateName);
            if (!string.IsNullOrEmpty(wantedVendor) && candVendor != "OTHER" &&
                !string.Equals(candVendor, wantedVendor, StringComparison.OrdinalIgnoreCase))
            {
                return -1;
            }

            string candNorm = NormalizeAlphanumeric(candidateName);
            string targetNorm = NormalizeAlphanumeric(searchTarget);

            int score = 0;
            if (string.Equals(candidateName, searchTarget, StringComparison.OrdinalIgnoreCase))
            {
                score += 1200;
            }
            else if (candNorm.Length > 0 && candNorm == targetNorm)
            {
                score += 1100;
            }

            List<string> tokens = ExtractSignificantTokens(searchTarget);
            List<string> stems = ExtractModelStems(tokens);
            bool wantedHasDigits = stems.Count > 0;
            bool digitHit = false;
            int tokHits = 0;

            for (int i = 0; i < tokens.Count; i++)
            {
                string tok = tokens[i];
                if (candNorm.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    tokHits++;
                    if (ContainsDigit(tok))
                    {
                        score += 160;
                        digitHit = true;
                    }
                    else
                    {
                        score += 40;
                    }
                }
            }

            if (!digitHit && wantedHasDigits)
            {
                for (int i = 0; i < stems.Count; i++)
                {
                    if (candNorm.IndexOf(stems[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        score += 220;
                        digitHit = true;
                        break;
                    }
                }
            }

            if (tokens.Count > 0 && tokHits == tokens.Count)
            {
                score += 300;
            }

            if (preferPcl6)
            {
                score += GetProtocolBonus(candidateName);
            }

            if (wantedHasDigits && !digitHit && score < 900)
            {
                return -1;
            }
            return score;
        }

        private static int GetProtocolBonus(string driverName)
        {
            if (Regex.IsMatch(driverName, @"(?i)(PCL\s*6|PCL6|PCL\s*XL)"))
            {
                return 180;
            }
            if (Regex.IsMatch(driverName, @"(?i)\bKX\b"))
            {
                return 150;
            }
            if (Regex.IsMatch(driverName, @"(?i)(PCL\s*5|PCL5)"))
            {
                return 80;
            }
            if (Regex.IsMatch(driverName, @"(?i)(\bPS\b|PostScript|KPDL)"))
            {
                return 40;
            }
            return 0;
        }

        private static string NormalizeAlphanumeric(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(char.ToLowerInvariant(ch));
                }
            }
            return sb.ToString();
        }

        private static List<string> ExtractSignificantTokens(string text)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrWhiteSpace(text))
            {
                return list;
            }
            MatchCollection matches = Regex.Matches(text.ToLowerInvariant(), @"[\p{L}\p{Nd}]+");
            for (int i = 0; i < matches.Count; i++)
            {
                string val = matches[i].Value;
                if (val.Length >= 3 && !StopWords.Contains(val) && !ContainsIgnoreCase(list, val))
                {
                    list.Add(val);
                }
            }
            return list;
        }

        private static List<string> ExtractModelStems(List<string> tokens)
        {
            List<string> stems = new List<string>();
            for (int i = 0; i < tokens.Count; i++)
            {
                string t = tokens[i];
                if (!ContainsDigit(t) || Regex.IsMatch(t, @"^\d+(?:dpi|bit)$"))
                {
                    continue;
                }
                string clean = Regex.Replace(t, @"^sl", string.Empty);
                if (clean.Length >= 3 && !stems.Contains(clean))
                {
                    stems.Add(clean);
                }
                string stripped = Regex.Replace(clean, @"(?<=\d)(?:idn|dwf|fdn|fdw|cdw|nd|dn|dw|nx|nf|fw|fn|cw|cn|f|d|n|w|x)$", string.Empty);
                if (stripped.Length >= 3 && !stems.Contains(stripped))
                {
                    stems.Add(stripped);
                }
                Match numM = Regex.Match(stripped, @"\d{3,}");
                if (numM.Success && !stems.Contains(numM.Value))
                {
                    stems.Add(numM.Value);
                }
            }
            return stems;
        }

        private static bool ContainsDigit(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsDigit(s[i]))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool ContainsIgnoreCase(List<string> list, string item)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], item, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string ReadInfTextSafe(string infPath)
        {
            try
            {
                return File.ReadAllText(infPath);
            }
            catch
            {
                try
                {
                    return File.ReadAllText(infPath, Encoding.Default);
                }
                catch
                {
                    return string.Empty;
                }
            }
        }
    }
}
