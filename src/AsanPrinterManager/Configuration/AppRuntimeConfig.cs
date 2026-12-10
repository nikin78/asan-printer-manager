using System;
using System.Collections.Generic;
using System.IO;

namespace AsanPrinterManager.Configuration
{
    /// <summary>
    /// Runtime configuration container with zero hardcoded internal IPs, passwords, SIDs, or asset IDs.
    /// Values are injected at runtime via environment variables (ASAN_*) or external secrets.local.json.
    /// </summary>
    public sealed class AppRuntimeConfig
    {
        public string AppVersion { get; set; }
        public string ServerHost { get; set; }
        public string InternalDnsHost { get; set; }
        public string DefaultUser { get; set; }
        public List<string> DefaultPasswords { get; private set; }
        public List<string> CandidateShares { get; private set; }
        public List<string> DriverSearchRoots { get; private set; }
        public string LocalBackupRoot { get; set; }
        public string LocalAppDataLogsDirectory { get; set; }
        public string ServerBackupSubfolderName { get; set; }
        public string ServerReportSubfolderName { get; set; }
        public string SecretsLoadedFrom { get; set; }

        public AppRuntimeConfig()
        {
            AppVersion = "2.0.1";
            ServerHost = string.Empty;
            InternalDnsHost = string.Empty;
            DefaultUser = string.Empty;
            DefaultPasswords = new List<string>();
            CandidateShares = new List<string>();
            DriverSearchRoots = new List<string>();
            string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            LocalBackupRoot = !string.IsNullOrWhiteSpace(desktopDir)
                ? desktopDir
                : @"C:\_AsanPrtOffline";
            ServerBackupSubfolderName = "_PRTBAK";
            ServerReportSubfolderName = "_REPORTS";
            SecretsLoadedFrom = string.Empty;

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
            {
                localAppData = Path.GetTempPath();
            }
            LocalAppDataLogsDirectory = Path.Combine(localAppData, "AsanPrinterManager", "Logs");
        }

        public IReadOnlyList<string> GetEffectiveShareCandidates()
        {
            List<string> shares = new List<string>();
            for (int i = 0; i < CandidateShares.Count; i++)
            {
                string s = CandidateShares[i];
                if (!string.IsNullOrWhiteSpace(s) && !ContainsIgnoreCase(shares, s))
                {
                    shares.Add(s.Trim());
                }
            }

            if (!string.IsNullOrWhiteSpace(ServerHost))
            {
                string host = ServerHost.Trim().TrimStart('\\');
                string shareA = string.Format(@"\\{0}\백업 작업", host);
                string shareB = string.Format(@"\\{0}\백업폴더", host);
                if (!ContainsIgnoreCase(shares, shareA))
                {
                    shares.Add(shareA);
                }
                if (!ContainsIgnoreCase(shares, shareB))
                {
                    shares.Add(shareB);
                }
            }
            return shares;
        }

        private static bool ContainsIgnoreCase(List<string> list, string target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], target, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
