using System;
using System.Collections.Generic;

namespace AsanPrinterManager.Models
{
    public sealed class RestoreOptions
    {
        public string BackupPackagePath { get; set; }
        public List<string> SelectedPrinterNames { get; private set; }
        public bool RestoreDefaultPrinter { get; set; }
        public int SpoolerTimeoutMilliseconds { get; set; }

        public RestoreOptions()
        {
            BackupPackagePath = string.Empty;
            SelectedPrinterNames = new List<string>();
            RestoreDefaultPrinter = true;
            SpoolerTimeoutMilliseconds = 10000;
        }
    }

    public sealed class RestoreItemResult
    {
        public string PrinterName { get; set; }
        public DeviceTier EffectiveTier { get; set; }
        public bool Success { get; set; }
        public bool SkippedAutoRestore { get; set; }
        public string AppliedPortName { get; set; }
        public string AppliedDriverName { get; set; }
        public bool DevModeRestored { get; set; }
        public bool SnmpDisabled { get; set; }
        public bool BidiDisabled { get; set; }
        public string Message { get; set; }
        public ZebraRestorePlan SemiAutoPlan { get; set; }
        public SpecialDisplayCardModel DisplayCard { get; set; }

        public RestoreItemResult()
        {
            PrinterName = string.Empty;
            EffectiveTier = DeviceTier.Standard;
            AppliedPortName = string.Empty;
            AppliedDriverName = string.Empty;
            Message = string.Empty;
        }
    }

    public sealed class RestoreBatchResult
    {
        public bool Success { get; set; }
        public int RestoredStandardCount { get; set; }
        public int FailedStandardCount { get; set; }
        public bool DefaultPrinterRestored { get; set; }
        public bool SpoolerRestoredToRunning { get; set; }
        public List<RestoreItemResult> ItemResults { get; private set; }
        public List<ZebraRestorePlan> SemiAutoPlans { get; private set; }
        public List<SpecialDisplayCardModel> DisplayOnlyCards { get; private set; }
        public List<string> Warnings { get; private set; }

        public RestoreBatchResult()
        {
            ItemResults = new List<RestoreItemResult>();
            SemiAutoPlans = new List<ZebraRestorePlan>();
            DisplayOnlyCards = new List<SpecialDisplayCardModel>();
            Warnings = new List<string>();
        }
    }

    public sealed class BugReportSavedEventArgs : EventArgs
    {
        public string ReportId { get; set; }
        public string Operation { get; set; }
        public string SavedDirectoryPath { get; set; }
        public string SummaryLogPath { get; set; }
        public string DetailJsonPath { get; set; }
        public bool SavedToServer { get; set; }
        public string MaskedErrorMessage { get; set; }
        public DateTime TimestampUtc { get; set; }

        public BugReportSavedEventArgs()
        {
            ReportId = string.Empty;
            Operation = string.Empty;
            SavedDirectoryPath = string.Empty;
            SummaryLogPath = string.Empty;
            DetailJsonPath = string.Empty;
            MaskedErrorMessage = string.Empty;
            TimestampUtc = DateTime.UtcNow;
        }
    }

    public sealed class BugReportResult
    {
        public bool Success { get; set; }
        public string ReportId { get; set; }
        public string SavedDirectoryPath { get; set; }
        public string SummaryLogPath { get; set; }
        public string DetailJsonPath { get; set; }
        public bool SavedToServer { get; set; }
        public string MaskedSummaryText { get; set; }
        public string MaskedJsonText { get; set; }

        public BugReportResult()
        {
            ReportId = string.Empty;
            SavedDirectoryPath = string.Empty;
            SummaryLogPath = string.Empty;
            DetailJsonPath = string.Empty;
            MaskedSummaryText = string.Empty;
            MaskedJsonText = string.Empty;
        }
    }
}
