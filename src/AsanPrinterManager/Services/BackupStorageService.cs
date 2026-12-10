using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using AsanPrinterManager.Abstractions;
using AsanPrinterManager.Configuration;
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
        private const string LanmanSharesRegPath = @"SYSTEM\CurrentControlSet\Services\LanmanServer\Shares";
        private static readonly string[] DefaultBackupShareNames = new string[] { "백업 작업", "백업폴더" };
        private static readonly Regex DiscoveredBackupShareRegex = new Regex(
            @"(?i)(백업|backup|prtbak)",
            RegexOptions.Compiled);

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
            bool hasLocalIp = NetworkAddressHelper.IsUsableIPv4(localPrimaryIp);
            if (!hasLocalIp)
            {
                res.State = NetworkConnectionState.IntranetDisconnected;
                res.StatusText = "사내망 미연결";
                res.DetailMessage = "유효한 로컬 IP가 감지되지 않았습니다.";
                return res;
            }

            string bakSub = string.IsNullOrWhiteSpace(_config.ServerBackupSubfolderName)
                ? "_PRTBAK"
                : _config.ServerBackupSubfolderName;
            string repSub = string.IsNullOrWhiteSpace(_config.ServerReportSubfolderName)
                ? "_REPORTS"
                : _config.ServerReportSubfolderName;

            IReadOnlyList<string> shares = _config.GetEffectiveShareCandidates();

            // 1) Explicit local directory share candidate (zero remote SMB overhead, Read-Only check)
            for (int i = 0; i < shares.Count; i++)
            {
                string cand = shares[i];
                if (!string.IsNullOrWhiteSpace(cand) &&
                    !cand.StartsWith(@"\\", StringComparison.Ordinal) &&
                    Directory.Exists(cand))
                {
                    return CompleteConnectedProbeResult(res, cand.Trim(), bakSub, repSub, "로컬 서버 공유 경로 연결 정상");
                }
            }

            string targetHost = ExtractTargetHost(_config.ServerHost, shares);
            bool isSelfHost = !string.IsNullOrWhiteSpace(targetHost) && IsSelfServerHost(targetHost, localPrimaryIp);

            // 2) Self-hosted backup server PC (configured self IP/host OR unconfigured self-hosted LanmanServer share)
            if (isSelfHost || (string.IsNullOrWhiteSpace(targetHost) && shares.Count == 0))
            {
                string selfSharePath;
                if (TryResolveSelfHostedBackupShareReadOnly(shares, localPrimaryIp, out selfSharePath))
                {
                    return CompleteConnectedProbeResult(res, selfSharePath, bakSub, repSub, "백업 서버(본인 PC 로컬 공유) 연결 정상");
                }
            }

            if (string.IsNullOrWhiteSpace(targetHost) || shares.Count == 0)
            {
                res.State = NetworkConnectionState.IntranetServerUnreachable;
                res.StatusText = "사내망 연결 · 서버 미응답";
                res.DetailMessage = "백업 서버 설정이 비어 있어 로컬 백업/복원 모드로 동작합니다.";
                return res;
            }

            if (!CheckTcpPort445(targetHost, 2000))
            {
                res.State = NetworkConnectionState.IntranetServerUnreachable;
                res.StatusText = "사내망 연결 · 서버 미응답";
                res.DetailMessage = "백업 서버 SMB(445) 응답이 없습니다. 로컬 저장을 사용하세요.";
                return res;
            }

            // 3) Remote SMB server resolution: existing session -> multi-format credentials + 1219 recovery + IPC$/NetShareEnum
            string resolvedRemoteShare = ResolveRemoteBackupShareReadOnly(targetHost, shares);
            if (!string.IsNullOrWhiteSpace(resolvedRemoteShare))
            {
                return CompleteConnectedProbeResult(res, resolvedRemoteShare, bakSub, repSub, "백업 서버 연결 정상");
            }

            res.State = NetworkConnectionState.IntranetServerUnreachable;
            res.StatusText = "사내망 연결 · 서버 미응답";
            res.DetailMessage = "서버 공유 폴더 인증 또는 접근에 실패했습니다.";
            return res;
        }

        private ServerProbeResult CompleteConnectedProbeResult(
            ServerProbeResult res,
            string activeShareRoot,
            string bakSub,
            string repSub,
            string detailMessage)
        {
            string bakRoot = Path.Combine(activeShareRoot, bakSub);
            string repRoot = Path.Combine(activeShareRoot, repSub);

            res.State = NetworkConnectionState.ServerConnected;
            res.StatusText = "사내망 · 서버 연결됨";
            res.ActiveServerBackupRoot = bakRoot;
            res.ActiveServerReportRoot = repRoot;
            res.DetailMessage = detailMessage;

            if (_bugReporter != null)
            {
                _bugReporter.ActiveServerLogDirectory = repRoot;
            }
            if (_logger != null)
            {
                _logger.Info("Network", "백업 서버 연결 확인 (Read-Only): " + bakRoot);
            }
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
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!string.IsNullOrWhiteSpace(desktop))
            {
                localRoots.Add(desktop);
            }

            if (!string.IsNullOrWhiteSpace(_config.LocalBackupRoot) && !IsBareDriveRootPath(_config.LocalBackupRoot))
            {
                localRoots.Add(_config.LocalBackupRoot);
            }

            if (!IsBareDriveRootPath(@"C:\_AsanPrtOffline"))
            {
                localRoots.Add(@"C:\_AsanPrtOffline");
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
            optC.IsAvailable = HasLogicalDriveLetterReadOnly(cDrive);
            list.Add(optC);

            // Check logical drive bitmap only (zero filesystem/volume I/O on D:\)
            string dDrive = @"D:\";
            QuickLocalRootOption optD = new QuickLocalRootOption();
            optD.Key = "D";
            optD.Label = @"D:\";
            optD.RootPath = dDrive;
            optD.IsAvailable = HasLogicalDriveLetterReadOnly(dDrive);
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
                        dirName.StartsWith("PrinterBackup", StringComparison.OrdinalIgnoreCase))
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

        private static bool IsBareDriveRootPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }
            try
            {
                string trimmed = path.Trim();
                if (trimmed.StartsWith(@"\\", StringComparison.Ordinal))
                {
                    return false;
                }
                string full = Path.GetFullPath(trimmed);
                string root = Path.GetPathRoot(full);
                return !string.IsNullOrEmpty(root) &&
                       string.Equals(full.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        internal static bool HasLogicalDriveLetterReadOnly(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Length < 2 || path[1] != ':')
            {
                return false;
            }
            char driveLetter = char.ToUpperInvariant(path[0]);
            try
            {
                string[] drives = Environment.GetLogicalDrives();
                for (int i = 0; i < drives.Length; i++)
                {
                    string d = drives[i];
                    if (!string.IsNullOrEmpty(d) && char.ToUpperInvariant(d[0]) == driveLetter)
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static bool IsSelfServerHost(string targetHost, string localPrimaryIp)
        {
            if (string.IsNullOrWhiteSpace(targetHost))
            {
                return false;
            }
            string h = targetHost.Trim();
            if (string.Equals(h, "localhost", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(h, "127.0.0.1", StringComparison.Ordinal) ||
                string.Equals(h, ".", StringComparison.Ordinal) ||
                string.Equals(h, Environment.MachineName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (!string.IsNullOrWhiteSpace(localPrimaryIp) &&
                string.Equals(h, localPrimaryIp.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            HashSet<string> allLocalIps = Win32PrinterSystemGateway.GetAllLocalUsableIpv4Addresses();
            return allLocalIps.Contains(h);
        }

        private static bool IsLanmanServerActiveReadOnly(string localPrimaryIp)
        {
            try
            {
                using (ServiceController sc = new ServiceController("LanmanServer"))
                {
                    if (sc.Status == ServiceControllerStatus.Running)
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
            return CheckTcpPort445("127.0.0.1", 600) ||
                   (NetworkAddressHelper.IsUsableIPv4(localPrimaryIp) && CheckTcpPort445(localPrimaryIp, 600));
        }

        private static bool TryResolveSelfHostedBackupShareReadOnly(
            IReadOnlyList<string> configuredShares,
            string localPrimaryIp,
            out string resolvedLocalSharePath)
        {
            resolvedLocalSharePath = string.Empty;
            if (!IsLanmanServerActiveReadOnly(localPrimaryIp))
            {
                return false;
            }

            Dictionary<string, string[]> rawShareEntries = ReadLanmanShareRegistryEntriesReadOnly();
            return TryMatchSelfHostedBackupShareEntries(
                rawShareEntries,
                configuredShares,
                HasLogicalDriveLetterReadOnly,
                out resolvedLocalSharePath);
        }

        public static bool TryMatchSelfHostedBackupShareEntries(
            IDictionary<string, string[]> lanmanShareEntries,
            IReadOnlyList<string> configuredShares,
            Func<string, bool> driveExistsPredicate,
            out string resolvedLocalSharePath)
        {
            resolvedLocalSharePath = string.Empty;
            if (lanmanShareEntries == null || lanmanShareEntries.Count == 0)
            {
                return false;
            }

            List<string> wantedShareNames = new List<string>();
            if (configuredShares != null)
            {
                for (int i = 0; i < configuredShares.Count; i++)
                {
                    string h;
                    string s;
                    if (NetworkAddressHelper.TryParseUncShare(configuredShares[i], out h, out s) &&
                        !ContainsIgnoreCase(wantedShareNames, s))
                    {
                        wantedShareNames.Add(s);
                    }
                }
            }
            for (int i = 0; i < DefaultBackupShareNames.Length; i++)
            {
                if (!ContainsIgnoreCase(wantedShareNames, DefaultBackupShareNames[i]))
                {
                    wantedShareNames.Add(DefaultBackupShareNames[i]);
                }
            }

            for (int i = 0; i < wantedShareNames.Count; i++)
            {
                string shareName = wantedShareNames[i];
                string[] lines;
                if (!lanmanShareEntries.TryGetValue(shareName, out lines) || lines == null)
                {
                    continue;
                }

                string localPath;
                int shareType;
                if (!TryParseLanmanShareDefinition(lines, out localPath, out shareType))
                {
                    continue;
                }
                if (shareType != 0 || string.IsNullOrWhiteSpace(localPath))
                {
                    continue;
                }
                if (driveExistsPredicate != null && !driveExistsPredicate(localPath))
                {
                    continue;
                }
                resolvedLocalSharePath = localPath;
                return true;
            }
            return false;
        }

        public static bool TryParseLanmanShareDefinition(
            string[] multiSzLines,
            out string localPath,
            out int shareType)
        {
            localPath = string.Empty;
            shareType = 0;
            if (multiSzLines == null)
            {
                return false;
            }
            for (int i = 0; i < multiSzLines.Length; i++)
            {
                string line = multiSzLines[i];
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }
                if (line.StartsWith("Path=", StringComparison.OrdinalIgnoreCase))
                {
                    localPath = line.Substring(5).Trim();
                }
                else if (line.StartsWith("Type=", StringComparison.OrdinalIgnoreCase))
                {
                    int parsedType;
                    if (int.TryParse(line.Substring(5).Trim(), out parsedType))
                    {
                        shareType = parsedType;
                    }
                }
            }
            return !string.IsNullOrWhiteSpace(localPath);
        }

        private static Dictionary<string, string[]> ReadLanmanShareRegistryEntriesReadOnly()
        {
            Dictionary<string, string[]> map = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(LanmanSharesRegPath, false))
                {
                    if (key == null)
                    {
                        return map;
                    }
                    string[] valueNames = key.GetValueNames();
                    for (int i = 0; i < valueNames.Length; i++)
                    {
                        string name = valueNames[i];
                        if (string.IsNullOrWhiteSpace(name) || name.EndsWith("$", StringComparison.Ordinal))
                        {
                            continue;
                        }
                        string[] lines = key.GetValue(name, null) as string[];
                        if (lines != null && lines.Length > 0)
                        {
                            map[name.Trim()] = lines;
                        }
                    }
                }
            }
            catch
            {
            }
            return map;
        }

        private static bool CheckTcpPort445(string host, int timeoutMs)
        {
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect(host, 445, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(timeoutMs);
                    if (!ok || !client.Connected)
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

        private string ResolveRemoteBackupShareReadOnly(string targetHost, IReadOnlyList<string> candidateShares)
        {
            // Step 1: Check existing open SMB session / Windows Credential Manager session first (no disconnect)
            string existing = TryFindAccessibleRemoteShareReadOnly(targetHost, candidateShares);
            if (!string.IsNullOrWhiteSpace(existing))
            {
                return existing;
            }

            if (_config.DefaultPasswords.Count == 0)
            {
                return string.Empty;
            }

            // Step 2: Multi-format user credentials + Win32 error 1219 session conflict recovery + IPC$ fallback
            string user = string.IsNullOrWhiteSpace(_config.DefaultUser) ? "admin" : _config.DefaultUser.Trim();
            string[] userFormats = BuildRemoteUserCandidates(targetHost, user);
            string ipcPath = string.Format(@"\\{0}\IPC$", targetHost);
            bool didReset1219 = false;

            for (int p = 0; p < _config.DefaultPasswords.Count; p++)
            {
                string pw = _config.DefaultPasswords[p];
                if (!RuntimeSecretsLoader.IsUsableSecretValue(pw))
                {
                    continue;
                }

                for (int u = 0; u < userFormats.Length; u++)
                {
                    string uFmt = userFormats[u];

                    // (A) Direct candidate share connection
                    for (int s = 0; s < candidateShares.Count; s++)
                    {
                        string candShare = candidateShares[s];
                        if (string.IsNullOrWhiteSpace(candShare) || !candShare.StartsWith(@"\\", StringComparison.Ordinal))
                        {
                            continue;
                        }
                        int rc = ConnectSmbResource(candShare, uFmt, pw);
                        if (rc == 1219 && !didReset1219)
                        {
                            didReset1219 = true;
                            string alreadyOk = TryFindAccessibleRemoteShareReadOnly(targetHost, candidateShares);
                            if (!string.IsNullOrWhiteSpace(alreadyOk))
                            {
                                return alreadyOk;
                            }
                            DisconnectHostSessions(targetHost, candidateShares);
                            rc = ConnectSmbResource(candShare, uFmt, pw);
                        }
                        if ((rc == 0 || rc == 85 || rc == 1219) && Directory.Exists(candShare))
                        {
                            return candShare;
                        }
                    }

                    // (B) IPC$ authentication followed by share discovery
                    DisconnectSmbResource(ipcPath);
                    int rcIpc = ConnectSmbResource(ipcPath, uFmt, pw);
                    if (rcIpc == 1219 && !didReset1219)
                    {
                        didReset1219 = true;
                        DisconnectHostSessions(targetHost, candidateShares);
                        rcIpc = ConnectSmbResource(ipcPath, uFmt, pw);
                    }
                    if (rcIpc == 0 || rcIpc == 1219)
                    {
                        string discovered = TryFindAccessibleRemoteShareReadOnly(targetHost, candidateShares);
                        if (!string.IsNullOrWhiteSpace(discovered))
                        {
                            return discovered;
                        }
                        for (int s = 0; s < candidateShares.Count; s++)
                        {
                            string candShare = candidateShares[s];
                            if (!string.IsNullOrWhiteSpace(candShare) && candShare.StartsWith(@"\\", StringComparison.Ordinal))
                            {
                                ConnectSmbResource(candShare, uFmt, pw);
                                if (Directory.Exists(candShare))
                                {
                                    return candShare;
                                }
                            }
                        }
                    }
                }
            }

            return string.Empty;
        }

        private static string TryFindAccessibleRemoteShareReadOnly(string targetHost, IReadOnlyList<string> candidateShares)
        {
            if (candidateShares != null)
            {
                for (int i = 0; i < candidateShares.Count; i++)
                {
                    string s = candidateShares[i];
                    if (!string.IsNullOrWhiteSpace(s) && s.StartsWith(@"\\", StringComparison.Ordinal))
                    {
                        try
                        {
                            if (Directory.Exists(s))
                            {
                                return s;
                            }
                        }
                        catch
                        {
                        }
                    }
                }
            }

            IReadOnlyList<string> netShares = EnumDiskSharesViaNetApi(targetHost);
            for (int i = 0; i < netShares.Count; i++)
            {
                string sh = netShares[i];
                if (DiscoveredBackupShareRegex.IsMatch(sh))
                {
                    string unc = string.Format(@"\\{0}\{1}", targetHost, sh);
                    try
                    {
                        if (Directory.Exists(unc))
                        {
                            return unc;
                        }
                    }
                    catch
                    {
                    }
                }
            }
            return string.Empty;
        }

        private static IReadOnlyList<string> EnumDiskSharesViaNetApi(string serverHost)
        {
            List<string> shares = new List<string>();
            if (string.IsNullOrWhiteSpace(serverHost))
            {
                return shares;
            }
            IntPtr bufPtr = IntPtr.Zero;
            try
            {
                int entriesRead;
                int totalEntries;
                int resumeHandle = 0;
                string uncServer = @"\\" + serverHost.Trim().TrimStart('\\');
                int rc = WinSpoolNative.NetShareEnum(
                    uncServer, 1, out bufPtr, 0xFFFFFFFFu, out entriesRead, out totalEntries, ref resumeHandle);
                if ((rc == 0 || rc == 234) && bufPtr != IntPtr.Zero && entriesRead > 0)
                {
                    int structSize = Marshal.SizeOf(typeof(WinSpoolNative.SHARE_INFO_1));
                    long baseAddr = bufPtr.ToInt64();
                    for (int i = 0; i < entriesRead; i++)
                    {
                        IntPtr itemPtr = new IntPtr(baseAddr + ((long)i * structSize));
                        WinSpoolNative.SHARE_INFO_1 info =
                            (WinSpoolNative.SHARE_INFO_1)Marshal.PtrToStructure(itemPtr, typeof(WinSpoolNative.SHARE_INFO_1));
                        uint baseType = info.shi1_type & 0x0FFFu;
                        if (baseType == 0u &&
                            !string.IsNullOrWhiteSpace(info.shi1_netname) &&
                            !info.shi1_netname.EndsWith("$", StringComparison.Ordinal))
                        {
                            shares.Add(info.shi1_netname.Trim());
                        }
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (bufPtr != IntPtr.Zero)
                {
                    WinSpoolNative.NetApiBufferFree(bufPtr);
                }
            }
            return shares;
        }

        private static string[] BuildRemoteUserCandidates(string hostName, string userName)
        {
            if (string.IsNullOrWhiteSpace(userName))
            {
                return new string[0];
            }
            string u = userName.Trim();
            if (u.IndexOf('\\') >= 0 || u.IndexOf('@') >= 0)
            {
                string[] parts = u.Split(new char[] { '\\', '@' }, StringSplitOptions.RemoveEmptyEntries);
                string plain = parts.Length > 0 ? parts[parts.Length - 1] : string.Empty;
                if (!string.IsNullOrWhiteSpace(plain) && !string.Equals(plain, u, StringComparison.OrdinalIgnoreCase))
                {
                    return new string[] { u, plain };
                }
                return new string[] { u };
            }
            if (!string.IsNullOrWhiteSpace(hostName))
            {
                return new string[] { u, hostName + "\\" + u, ".\\" + u };
            }
            return new string[] { u, ".\\" + u };
        }

        private static int ConnectSmbResource(string remoteUnc, string userName, string password)
        {
            WinSpoolNative.NETRESOURCE nr = new WinSpoolNative.NETRESOURCE();
            nr.dwType = 0;
            nr.lpRemoteName = remoteUnc;
            return WinSpoolNative.WNetAddConnection2W(nr, password, userName, 0);
        }

        private static void DisconnectSmbResource(string remoteUnc)
        {
            if (string.IsNullOrWhiteSpace(remoteUnc))
            {
                return;
            }
            try
            {
                WinSpoolNative.WNetCancelConnection2W(remoteUnc, 0, true);
            }
            catch
            {
            }
        }

        private static void DisconnectHostSessions(string hostName, IReadOnlyList<string> candidateShares)
        {
            if (string.IsNullOrWhiteSpace(hostName))
            {
                return;
            }
            DisconnectSmbResource(string.Format(@"\\{0}\IPC$", hostName));
            if (candidateShares != null)
            {
                for (int i = 0; i < candidateShares.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(candidateShares[i]) &&
                        candidateShares[i].StartsWith(@"\\", StringComparison.Ordinal))
                    {
                        DisconnectSmbResource(candidateShares[i]);
                    }
                }
            }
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
