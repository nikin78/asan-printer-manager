using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AsanPrinterManager.Abstractions;
using AsanPrinterManager.Configuration;
using AsanPrinterManager.Models;
using AsanPrinterManager.Utilities;

namespace AsanPrinterManager.Services
{
    /// <summary>
    /// Unattended automatic bug & execution log reporting service.
    /// Masks sensitive data (passwords, SIDs, inline secrets) without any user dialog
    /// and writes to Server Log Directory (if online & writable) -> %LOCALAPPDATA%\AsanPrinterManager\Logs -> Local Backup Folder,
    /// raising ReportSaved for UI banner/toast notification.
    /// </summary>
    public sealed class AutoBugReportService
    {
        private readonly AppRuntimeConfig _config;
        private readonly IExecutionLogger _logger;
        private readonly object _secretLock = new object();
        private readonly List<string> _extraSecrets = new List<string>();

        public string ActiveServerLogDirectory { get; set; }

        public event EventHandler<BugReportSavedEventArgs> ReportSaved;

        public AutoBugReportService(AppRuntimeConfig config, IExecutionLogger logger)
        {
            _config = config ?? new AppRuntimeConfig();
            _logger = logger;
            ActiveServerLogDirectory = string.Empty;
        }

        public void RegisterRuntimeSecret(string secret)
        {
            if (string.IsNullOrWhiteSpace(secret) || secret.Length < 3)
            {
                return;
            }
            lock (_secretLock)
            {
                if (!_extraSecrets.Contains(secret))
                {
                    _extraSecrets.Add(secret);
                }
            }
        }

        public BugReportResult ReportException(string operation, Exception exception, string contextNote)
        {
            string errText = exception != null ? exception.ToString() : "Unknown Exception";
            return WriteUnattendedReport(operation, errText, contextNote);
        }

        public BugReportResult ReportFailure(string operation, string errorSummary, string contextNote)
        {
            return WriteUnattendedReport(operation, errorSummary ?? "Unspecified Failure", contextNote);
        }

        private BugReportResult WriteUnattendedReport(string operation, string rawErrorText, string rawContextNote)
        {
            BugReportResult result = new BugReportResult();
            try
            {
                List<string> secrets = CollectAllSecrets();
                DateTime nowLocal = DateTime.Now;
                string stamp = nowLocal.ToString("yyyyMMdd_HHmmss_fff");
                string reportId = string.Format("BUG_{0}_{1}", stamp, Guid.NewGuid().ToString("N").Substring(0, 6));

                string safeOp = SensitiveDataMasker.Mask(operation ?? "General", secrets);
                string maskedErr = SensitiveDataMasker.Mask(rawErrorText ?? string.Empty, secrets);
                string maskedCtx = SensitiveDataMasker.Mask(rawContextNote ?? string.Empty, secrets);

                List<string> maskedLogs = new List<string>();
                if (_logger != null)
                {
                    IReadOnlyList<string> rawLines = _logger.GetSnapshotLines();
                    for (int i = 0; i < rawLines.Count; i++)
                    {
                        maskedLogs.Add(SensitiveDataMasker.Mask(rawLines[i], secrets));
                    }
                }

                StringBuilder summarySb = new StringBuilder();
                summarySb.AppendLine("=========================================================================");
                summarySb.AppendLine(string.Format(" Asan Printer Manager Unattended Auto Bug Report (v{0})", _config.AppVersion));
                summarySb.AppendLine("=========================================================================");
                summarySb.AppendLine(" Report ID   : " + reportId);
                summarySb.AppendLine(" Timestamp   : " + nowLocal.ToString("yyyy-MM-dd HH:mm:ss"));
                summarySb.AppendLine(" Operation   : " + safeOp);
                summarySb.AppendLine(" OS Version  : " + Environment.OSVersion.VersionString);
                summarySb.AppendLine(" 64-Bit Proc : " + Environment.Is64BitProcess);
                if (!string.IsNullOrWhiteSpace(maskedCtx))
                {
                    summarySb.AppendLine(" Context     : " + maskedCtx);
                }
                summarySb.AppendLine("");
                summarySb.AppendLine("[Error / Exception]");
                summarySb.AppendLine(maskedErr);
                summarySb.AppendLine("");
                summarySb.AppendLine(string.Format("[Execution Log ({0} lines)]", maskedLogs.Count));
                for (int i = 0; i < maskedLogs.Count; i++)
                {
                    summarySb.AppendLine(maskedLogs[i]);
                }

                string finalSummary = SensitiveDataMasker.Mask(summarySb.ToString(), secrets);

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["ReportVersion"] = 2;
                payload["ReportId"] = reportId;
                payload["CreatedAt"] = nowLocal.ToString("yyyy-MM-dd HH:mm:ss");
                payload["AppVersion"] = _config.AppVersion;
                payload["Operation"] = safeOp;
                payload["Context"] = maskedCtx;
                payload["ErrorDetail"] = maskedErr;
                payload["Is64BitProcess"] = Environment.Is64BitProcess;
                payload["OsVersion"] = Environment.OSVersion.VersionString;
                payload["ExecutionLogs"] = maskedLogs;

                string finalJson = SensitiveDataMasker.Mask(JsonSerializerHelper.Serialize(payload, true), secrets);

                bool savedToServer;
                string targetDir = ResolveWritableReportDirectory(reportId, out savedToServer);
                if (string.IsNullOrEmpty(targetDir))
                {
                    return result;
                }

                string logPath = Path.Combine(targetDir, reportId + ".log");
                string jsonPath = Path.Combine(targetDir, reportId + ".json");
                UTF8Encoding utf8 = new UTF8Encoding(false);
                File.WriteAllText(logPath, finalSummary, utf8);
                File.WriteAllText(jsonPath, finalJson, utf8);

                result.Success = true;
                result.ReportId = reportId;
                result.SavedDirectoryPath = targetDir;
                result.SummaryLogPath = logPath;
                result.DetailJsonPath = jsonPath;
                result.SavedToServer = savedToServer;
                result.MaskedSummaryText = finalSummary;
                result.MaskedJsonText = finalJson;

                RaiseReportSaved(result, safeOp, maskedErr);
            }
            catch
            {
                // Unattended logger must never throw secondary unhandled exceptions.
            }
            return result;
        }

        private string ResolveWritableReportDirectory(string reportId, out bool isServer)
        {
            isServer = false;

            // 1) Server Log Folder (when online and writable)
            if (!string.IsNullOrWhiteSpace(ActiveServerLogDirectory))
            {
                string serverDir = TryPrepareWritableDirectory(Path.Combine(ActiveServerLogDirectory, reportId));
                if (!string.IsNullOrEmpty(serverDir))
                {
                    isServer = true;
                    return serverDir;
                }
            }

            // 2) Local AppData Logs Folder (%LOCALAPPDATA%\AsanPrinterManager\Logs)
            if (!string.IsNullOrWhiteSpace(_config.LocalAppDataLogsDirectory))
            {
                string localAppDir = TryPrepareWritableDirectory(Path.Combine(_config.LocalAppDataLogsDirectory, reportId));
                if (!string.IsNullOrEmpty(localAppDir))
                {
                    return localAppDir;
                }
            }

            // 3) Local Backup Folder fallback
            if (!string.IsNullOrWhiteSpace(_config.LocalBackupRoot))
            {
                string backupLogsDir = TryPrepareWritableDirectory(Path.Combine(_config.LocalBackupRoot, "Logs", reportId));
                if (!string.IsNullOrEmpty(backupLogsDir))
                {
                    return backupLogsDir;
                }
            }

            return null;
        }

        private static string TryPrepareWritableDirectory(string candidateDirectory)
        {
            try
            {
                if (!Directory.Exists(candidateDirectory))
                {
                    Directory.CreateDirectory(candidateDirectory);
                }
                string probePath = Path.Combine(candidateDirectory, ".probe.tmp");
                File.WriteAllText(probePath, "ok");
                File.Delete(probePath);
                return candidateDirectory;
            }
            catch
            {
                return null;
            }
        }

        private List<string> CollectAllSecrets()
        {
            List<string> secrets = new List<string>();
            for (int i = 0; i < _config.DefaultPasswords.Count; i++)
            {
                string pw = _config.DefaultPasswords[i];
                if (!string.IsNullOrWhiteSpace(pw))
                {
                    secrets.Add(pw);
                }
            }
            lock (_secretLock)
            {
                for (int i = 0; i < _extraSecrets.Count; i++)
                {
                    if (!secrets.Contains(_extraSecrets[i]))
                    {
                        secrets.Add(_extraSecrets[i]);
                    }
                }
            }
            return secrets;
        }

        private void RaiseReportSaved(BugReportResult result, string operation, string maskedError)
        {
            EventHandler<BugReportSavedEventArgs> handler = ReportSaved;
            if (handler == null)
            {
                return;
            }
            BugReportSavedEventArgs args = new BugReportSavedEventArgs();
            args.ReportId = result.ReportId;
            args.Operation = operation;
            args.SavedDirectoryPath = result.SavedDirectoryPath;
            args.SummaryLogPath = result.SummaryLogPath;
            args.DetailJsonPath = result.DetailJsonPath;
            args.SavedToServer = result.SavedToServer;
            args.MaskedErrorMessage = maskedError;
            args.TimestampUtc = DateTime.UtcNow;
            handler(this, args);
        }
    }
}
