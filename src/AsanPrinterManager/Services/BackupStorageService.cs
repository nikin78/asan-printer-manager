using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using AsanPrinterManager.Abstractions;
using AsanPrinterManager.Configuration;
using AsanPrinterManager.Models;
using AsanPrinterManager.Native;
using AsanPrinterManager.Utilities;

namespace AsanPrinterManager.Services
{
    public enum NetworkConnectionState
    {
        Checking = 0,
        ServerConnected = 1,
        IntranetServerUnreachable = 2,
        IntranetDisconnected = 3
    }

    public sealed class ServerProbeResult
    {
        public NetworkConnectionState State { get; set; }
        public string StatusText { get; set; }
        public string ActiveServerBackupRoot { get; set; }
        public string ActiveServerReportRoot { get; set; }
        public string DetailMessage { get; set; }

        public ServerProbeResult()
        {
            State = NetworkConnectionState.Checking;
            StatusText = "네트워크 확인 중";
            ActiveServerBackupRoot = string.Empty;
            ActiveServerReportRoot = string.Empty;
            DetailMessage = string.Empty;
        }
    }

    public sealed class QuickLocalRootOption
    {
        public string Key { get; set; }
        public string Label { get; set; }
        public string RootPath { get; set; }
        public bool IsAvailable { get; set; }

        public QuickLocalRootOption()
        {
            Key = string.Empty;
            Label = string.Empty;
            RootPath = string.Empty;
        }
    }

    public sealed class BackupPackageCandidate
    {
        public string DisplayName { get; set; }
        public string FullPath { get; set; }
        public string SourceType { get; set; }
        public bool IsServer { get; set; }
        public bool IsExactPcMatch { get; set; }
        public string SourceComputer { get; set; }
        public string SourceIp { get; set; }
        public string ExportedAt { get; set; }
        public int PrinterCount { get; set; }
        public DateTime LastWriteUtc { get; set; }

        public BackupPackageCandidate()
        {
            DisplayName = string.Empty;
            FullPath = string.Empty;
            SourceType = "로컬";
            SourceComputer = string.Empty;
            SourceIp = string.Empty;
            ExportedAt = string.Empty;
        }

        public override string ToString()
        {
            return DisplayName;
        }
    }

    public interface IBackupStorageService
    {
        ServerProbeResult ProbeServerStatus(string localPrimaryIp);
        IReadOnlyList<BackupPackageCandidate> DiscoverBackupPackages(
            string activeServerBackupRoot,
            string currentComputerName,
            string currentIp,
            IEnumerable<string> extraLocalRoots);
        IReadOnlyList<QuickLocalRootOption> GetQuickLocalRoots();
    }

    public sealed class BackupStorageService : IBackupStorageService
    {
        private readonly AppRuntimeConfig _config;
        private readonly AutoBugReportService _bugReporter;
        private readonly IExecutionLogger _logger;

        public BackupStorageService(
            AppRuntimeConfig config,
            AutoBugReportService bugReporter,
            IExecutionLogger logger)
        {
            _config = config ?? new AppRuntimeConfig();
            _bugReporter = bugReporter;
            _logger = logger;
        }

        public ServerProbeResult ProbeServerStatus(string localPrimaryIp)
        {
            ServerProbeResult res = new ServerProbeResult();
            IReadOnlyList<string> shares = _config.GetEffectiveShareCandidates();
            string targetHost = ExtractTargetHost(_config.ServerHost, shares);

            if (string.IsNullOrWhiteSpace(targetHost) || shares.Count == 0)
            {
                bool hasLocalIp = NetworkAddressHelper.IsUsableIPv4(localPrimaryIp);
                res.State = hasLocalIp
                    ? NetworkConnectionState.IntranetServerUnreachable
                    : NetworkConnectionState.IntranetDisconnected;
                res.StatusText = hasLocalIp ? "사내망 연결 · 서버 미응답" : "사내망 미연결";
                res.DetailMessage = hasLocalIp
                    ? "백업 서버 설정이 비어 있어 로컬 백업/복원 모드로 동작합니다."
                    : "네트워크 및 서버 설정이 없어 로컬 저장 모드로 동작합니다.";
                return res;
            }

            if (!NetworkAddressHelper.IsUsableIPv4(localPrimaryIp))
            {
                res.State = NetworkConnectionState.IntranetDisconnected;
                res.StatusText = "사내망 미연결";
                res.DetailMessage = "유효한 로컬 IP가 감지되지 않았습니다.";
                return res;
            }

            if (!CheckTcpPort445(targetHost, 1200))
            {
                res.State = NetworkConnectionState.IntranetServerUnreachable;
                res.StatusText = "사내망 연결 · 서버 미응답";
                res.DetailMessage = "백업 서버 SMB(445) 응답이 없습니다. 로컬 저장을 사용하세요.";
                return res;
            }

            for (int i = 0; i < shares.Count; i++)
            {
                string shareRoot = shares[i];
                if (!Directory.Exists(shareRoot))
                {
                    TryAuthenticateShare(shareRoot);
                }
                if (!Directory.Exists(shareRoot))
                {
                    continue;
                }

                string bakSub = string.IsNullOrWhiteSpace(_config.ServerBackupSubfolderName)
                    ? "_PRTBAK"
                    : _config.ServerBackupSubfolderName;
                string repSub = string.IsNullOrWhiteSpace(_config.ServerReportSubfolderName)
                    ? "_REPORTS"
                    : _config.ServerReportSubfolderName;

                string bakRoot = Path.Combine(shareRoot, bakSub);
                string repRoot = Path.Combine(shareRoot, repSub);

                if (EnsureOrCheckDirectoryExists(bakRoot))
                {
                    res.State = NetworkConnectionState.ServerConnected;
                    res.StatusText = "사내망 · 서버 연결됨";
                    res.ActiveServerBackupRoot = bakRoot;
                    if (EnsureOrCheckDirectoryExists(repRoot))
                    {
                        res.ActiveServerReportRoot = repRoot;
                        if (_bugReporter != null)
                        {
                            _bugReporter.ActiveServerLogDirectory = repRoot;
                        }
                    }
                    res.DetailMessage = "백업 서버 연결 정상";
                    if (_logger != null)
                    {
                        _logger.Info("Network", "백업 서버 연결 확인: " + bakRoot);
                    }
                    return res;
                }
            }

            res.State = NetworkConnectionState.IntranetServerUnreachable;
            res.StatusText = "사내망 연결 · 서버 미응답";
            res.DetailMessage = "서버 공유 폴더 인증 또는 접근에 실패했습니다.";
            return res;
        }

        public IReadOnlyList<BackupPackageCandidate> DiscoverBackupPackages(
            string activeServerBackupRoot,
            string currentComputerName,
            string currentIp,
            IEnumerable<string> extraLocalRoots)
        {
            List<BackupPackageCandidate> items = new List<BackupPackageCandidate>();
            HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(activeServerBackupRoot) && Directory.Exists(activeServerBackupRoot))
            {
                ScanRootForBackups(activeServerBackupRoot, true, currentComputerName, currentIp, seenPaths, items);
            }

            List<string> localRoots = new List<string>();
            IReadOnlyList<QuickLocalRootOption> quickRoots = GetQuickLocalRoots();
            for (int i = 0; i < quickRoots.Count; i++)
            {
                if (quickRoots[i].IsAvailable && !string.IsNullOrWhiteSpace(quickRoots[i].RootPath))
                {
                    localRoots.Add(quickRoots[i].RootPath);
                }
            }
            if (!string.IsNullOrWhiteSpace(_config.LocalBackupRoot))
            {
                localRoots.Add(_config.LocalBackupRoot);
            }
            if (extraLocalRoots != null)
            {
                foreach (string r in extraLocalRoots)
                {
                    if (!string.IsNullOrWhiteSpace(r))
                    {
                        localRoots.Add(r.Trim());
                    }
                }
            }

            for (int i = 0; i < localRoots.Count; i++)
            {
                string root = localRoots[i];
                if (Directory.Exists(root))
                {
                    ScanRootForBackups(root, false, currentComputerName, currentIp, seenPaths, items);
                }
            }

            items.Sort(CompareCandidates);
            return items;
        }

        public IReadOnlyList<QuickLocalRootOption> GetQuickLocalRoots()
        {
            List<QuickLocalRootOption> list = new List<QuickLocalRootOption>();

            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            QuickLocalRootOption optDesktop = new QuickLocalRootOption();
            optDesktop.Key = "DESKTOP";
            optDesktop.Label = "바탕화면";
            optDesktop.RootPath = desktop ?? string.Empty;
            optDesktop.IsAvailable = !string.IsNullOrWhiteSpace(desktop) && Directory.Exists(desktop);
            list.Add(optDesktop);

            string cDrive = @"C:\";
            QuickLocalRootOption optC = new QuickLocalRootOption();
            optC.Key = "C";
            optC.Label = @"C:\";
            optC.RootPath = cDrive;
            optC.IsAvailable = Directory.Exists(cDrive);
            list.Add(optC);

            string dDrive = @"D:\";
            bool dReady = false;
            try
            {
                DriveInfo di = new DriveInfo("D");
                dReady = di.IsReady && Directory.Exists(dDrive);
            }
            catch
            {
                dReady = false;
            }
            QuickLocalRootOption optD = new QuickLocalRootOption();
            optD.Key = "D";
            optD.Label = @"D:\";
            optD.RootPath = dDrive;
            optD.IsAvailable = dReady;
            list.Add(optD);

            return list;
        }

        private static void ScanRootForBackups(
            string rootDirectory,
            bool isServer,
            string currentComputerName,
            string currentIp,
            HashSet<string> seenPaths,
            List<BackupPackageCandidate> results)
        {
            try
            {
                if (File.Exists(Path.Combine(rootDirectory, "PrinterBackup.json")))
                {
                    TryAddCandidateDirectory(rootDirectory, isServer, currentComputerName, currentIp, seenPaths, results);
                }

                string[] subDirs = Directory.GetDirectories(rootDirectory);
                for (int i = 0; i < subDirs.Length; i++)
                {
                    string dirPath = subDirs[i];
                    string dirName = Path.GetFileName(dirPath);
                    if (string.IsNullOrWhiteSpace(dirName))
                    {
                        continue;
                    }
                    if (isServer && dirName.StartsWith("_", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    if (dirName.StartsWith("@프린터백업_", StringComparison.OrdinalIgnoreCase) ||
                        File.Exists(Path.Combine(dirPath, "PrinterBackup.json")))
                    {
                        TryAddCandidateDirectory(dirPath, isServer, currentComputerName, currentIp, seenPaths, results);
                    }
                }

                string[] zips = Directory.GetFiles(rootDirectory, "*.zip");
                for (int i = 0; i < zips.Length; i++)
                {
                    string zipName = Path.GetFileName(zips[i]);
                    if (zipName.StartsWith("@프린터백업_", StringComparison.OrdinalIgnoreCase) ||
                        zipName.IndexOf("PrinterBackup", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        TryAddCandidateZip(zips[i], isServer, currentComputerName, currentIp, seenPaths, results);
                    }
                }
            }
            catch
            {
            }
        }

        private static void TryAddCandidateDirectory(
            string dirPath,
            bool isServer,
            string currentComputerName,
            string currentIp,
            HashSet<string> seenPaths,
            List<BackupPackageCandidate> results)
        {
            string full = Path.GetFullPath(dirPath);
            if (seenPaths.Contains(full))
            {
                return;
            }
            string jsonPath = Path.Combine(full, "PrinterBackup.json");
            if (!File.Exists(jsonPath))
            {
                return;
            }

            try
            {
                string raw = File.ReadAllText(jsonPath, Encoding.UTF8);
                IDictionary<string, object> map = JsonSerializerHelper.DeserializeObjectGraph(raw);
                string srcPc = JsonSerializerHelper.GetString(map, "SourceComputer", string.Empty);
                string srcIp = JsonSerializerHelper.GetString(map, "SourceIP", string.Empty);
                string exportedAt = JsonSerializerHelper.GetString(map, "ExportedAt", string.Empty);
                List<IDictionary<string, object>> printers = JsonSerializerHelper.GetObjectList(map, "Printers");

                bool match = IsPcOrIpMatch(srcPc, srcIp, Path.GetFileName(full), currentComputerName, currentIp);

                BackupPackageCandidate cand = new BackupPackageCandidate();
                cand.FullPath = full;
                cand.IsServer = isServer;
                cand.SourceType = isServer ? "서버" : "로컬";
                cand.IsExactPcMatch = match;
                cand.SourceComputer = srcPc;
                cand.SourceIp = srcIp;
                cand.ExportedAt = exportedAt;
                cand.PrinterCount = printers.Count;
                cand.LastWriteUtc = File.GetLastWriteTimeUtc(jsonPath);
                cand.DisplayName = BuildCandidateDisplayName(cand, Path.GetFileName(full));

                seenPaths.Add(full);
                results.Add(cand);
            }
            catch
            {
            }
        }

        private static void TryAddCandidateZip(
            string zipPath,
            bool isServer,
            string currentComputerName,
            string currentIp,
            HashSet<string> seenPaths,
            List<BackupPackageCandidate> results)
        {
            string full = Path.GetFullPath(zipPath);
            if (seenPaths.Contains(full))
            {
                return;
            }
            string fileName = Path.GetFileName(full);
            bool match = IsPcOrIpMatch(string.Empty, string.Empty, fileName, currentComputerName, currentIp);

            BackupPackageCandidate cand = new BackupPackageCandidate();
            cand.FullPath = full;
            cand.IsServer = isServer;
            cand.SourceType = isServer ? "서버" : "로컬";
            cand.IsExactPcMatch = match;
            cand.LastWriteUtc = File.GetLastWriteTimeUtc(full);
            cand.DisplayName = string.Format("[{0}{1}] {2}",
                cand.SourceType,
                cand.IsExactPcMatch ? " · 일치" : string.Empty,
                fileName);

            seenPaths.Add(full);
            results.Add(cand);
        }

        private static bool IsPcOrIpMatch(
            string srcPc,
            string srcIp,
            string folderName,
            string currentPc,
            string currentIp)
        {
            if (!string.IsNullOrWhiteSpace(currentPc) &&
                !string.IsNullOrWhiteSpace(srcPc) &&
                string.Equals(srcPc.Trim(), currentPc.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (!string.IsNullOrWhiteSpace(currentIp) &&
                !string.Equals(currentIp, "NO_IP", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(srcIp) &&
                string.Equals(srcIp.Trim(), currentIp.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (!string.IsNullOrWhiteSpace(currentPc) &&
                !string.IsNullOrWhiteSpace(folderName) &&
                folderName.IndexOf(currentPc.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
            return false;
        }

        private static string BuildCandidateDisplayName(BackupPackageCandidate cand, string folderName)
        {
            string tag = cand.IsExactPcMatch ? cand.SourceType + " · 일치" : cand.SourceType;
            string datePart = string.IsNullOrWhiteSpace(cand.ExportedAt)
                ? cand.LastWriteUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                : cand.ExportedAt;
            return string.Format("[{0}] {1} ({2}, {3}대)", tag, folderName, datePart, cand.PrinterCount);
        }

        private static int CompareCandidates(BackupPackageCandidate a, BackupPackageCandidate b)
        {
            int rankA = GetCandidatePriorityRank(a);
            int rankB = GetCandidatePriorityRank(b);
            int cmp = rankA.CompareTo(rankB);
            if (cmp != 0)
            {
                return cmp;
            }
            return b.LastWriteUtc.CompareTo(a.LastWriteUtc);
        }

        private static int GetCandidatePriorityRank(BackupPackageCandidate c)
        {
            if (c.IsServer && c.IsExactPcMatch) return 0;
            if (!c.IsServer && c.IsExactPcMatch) return 1;
            if (c.IsServer) return 2;
            return 3;
        }

        private static string ExtractTargetHost(string serverHost, IReadOnlyList<string> shares)
        {
            if (!string.IsNullOrWhiteSpace(serverHost))
            {
                return serverHost.Trim().TrimStart('\\');
            }
            if (shares != null)
            {
                for (int i = 0; i < shares.Count; i++)
                {
                    string h;
                    string s;
                    if (NetworkAddressHelper.TryParseUncShare(shares[i], out h, out s))
                    {
                        return h;
                    }
                }
            }
            return string.Empty;
        }

        private static bool CheckTcpPort445(string host, int timeoutMs)
        {
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect(host, 445, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(timeoutMs);
                    if (!ok)
                    {
                        return false;
                    }
                    client.EndConnect(ar);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private void TryAuthenticateShare(string shareRoot)
        {
            string host;
            string share;
            if (!NetworkAddressHelper.TryParseUncShare(shareRoot, out host, out share))
            {
                return;
            }
            if (_config.DefaultPasswords.Count == 0)
            {
                return;
            }
            string user = string.IsNullOrWhiteSpace(_config.DefaultUser) ? "admin" : _config.DefaultUser;
            string[] userFormats = new string[] { user, host + "\\" + user, ".\\" + user };

            for (int p = 0; p < _config.DefaultPasswords.Count; p++)
            {
                string pw = _config.DefaultPasswords[p];
                for (int u = 0; u < userFormats.Length; u++)
                {
                    WinSpoolNative.NETRESOURCE nr = new WinSpoolNative.NETRESOURCE();
                    nr.dwType = 0;
                    nr.lpRemoteName = shareRoot;
                    int rc = WinSpoolNative.WNetAddConnection2W(nr, pw, userFormats[u], 0);
                    if (rc == 0)
                    {
                        return;
                    }
                }
            }
        }

        private static bool EnsureOrCheckDirectoryExists(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    return true;
                }
                Directory.CreateDirectory(path);
                return Directory.Exists(path);
            }
            catch
            {
                return false;
            }
        }
    }
}
