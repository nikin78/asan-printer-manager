using System;
using System.Collections.Generic;

namespace AsanPrinterManager.Models
{
    public sealed class BackedUpPrinterItem
    {
        public string Name { get; set; }
        public string DriverName { get; set; }
        public string DriverVersion { get; set; }
        public string DriverInfPath { get; set; }
        public string PortName { get; set; }
        public string OriginalPortName { get; set; }
        public string PortKind { get; set; }
        public StandardizedPortInfo StandardPort { get; set; }
        public string ConnectionName { get; set; }
        public bool Default { get; set; }
        public string VendorName { get; set; }
        public int VendorPriorityRank { get; set; }
        public string DeviceTierCode { get; set; }
        public string SpecialSubType { get; set; }
        public string Category { get; set; }
        public string ZebraGeneration { get; set; }
        public string ZebraConfigFileRelPath { get; set; }
        public bool BackedUpWhileUsbOffline { get; set; }
        public DevModeSummary DevMode { get; set; }
        public string RawDevModeBase64 { get; set; }
        public Dictionary<string, string> DriverDataSummary { get; set; }

        // Legacy v1.x backward-compatibility fields
        public string SpecialType { get; set; }
        public string SpecialDatFile { get; set; }
        public string SpecialRegFile { get; set; }
        public string WsdTargetIp { get; set; }
        public string WsdModelName { get; set; }
        public string WsdTargetMode { get; set; }
        public string WsdTargetShare { get; set; }
        public string BackupStatusCode { get; set; }
        public string BackupStatusText { get; set; }
        public string BackupReason { get; set; }

        public BackedUpPrinterItem()
        {
            Name = string.Empty;
            DriverName = string.Empty;
            DriverVersion = string.Empty;
            DriverInfPath = string.Empty;
            PortName = string.Empty;
            OriginalPortName = string.Empty;
            PortKind = string.Empty;
            StandardPort = new StandardizedPortInfo();
            ConnectionName = string.Empty;
            VendorName = "OTHER";
            VendorPriorityRank = (int)VendorPriority.Other;
            DeviceTierCode = DeviceTier.Standard.ToString();
            SpecialSubType = "STANDARD";
            Category = "일반";
            ZebraGeneration = ZebraDriverGeneration.Unknown.ToString();
            ZebraConfigFileRelPath = string.Empty;
            DevMode = new DevModeSummary();
            RawDevModeBase64 = string.Empty;
            DriverDataSummary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            SpecialType = "STANDARD";
            SpecialDatFile = string.Empty;
            SpecialRegFile = string.Empty;
            WsdTargetIp = string.Empty;
            WsdModelName = string.Empty;
            WsdTargetMode = string.Empty;
            WsdTargetShare = string.Empty;
            BackupStatusCode = "Healthy";
            BackupStatusText = "정상";
            BackupReason = string.Empty;
        }

        public DeviceTier GetDeviceTier()
        {
            DeviceTier parsed;
            if (!string.IsNullOrWhiteSpace(DeviceTierCode) && Enum.TryParse(DeviceTierCode, true, out parsed))
            {
                return parsed;
            }
            return DeviceTier.Standard;
        }
    }

    public sealed class ExcludedPrinterRecord
    {
        public string PrinterName { get; set; }
        public string DriverName { get; set; }
        public string PortName { get; set; }
        public string ReasonCode { get; set; }
        public string ReasonDetail { get; set; }

        public ExcludedPrinterRecord()
        {
            PrinterName = string.Empty;
            DriverName = string.Empty;
            PortName = string.Empty;
            ReasonCode = ExclusionReasonCode.None.ToString();
            ReasonDetail = string.Empty;
        }
    }

    public sealed class BackupNoteItem
    {
        public string Level { get; set; }
        public string Target { get; set; }
        public string Message { get; set; }

        public BackupNoteItem()
        {
            Level = "Info";
            Target = string.Empty;
            Message = string.Empty;
        }
    }

    public sealed class BackupManifest
    {
        public string SchemaVersion { get; set; }
        public int FormatVersion { get; set; }
        public string AppVersion { get; set; }
        public string PackageFolderName { get; set; }
        public string SourceComputer { get; set; }
        public string SourceIP { get; set; }
        public string SourceOsName { get; set; }
        public int SourceOsBuild { get; set; }
        public bool SourceIsWin11 { get; set; }
        public bool IsReadOnlyBackup { get; set; }
        public string ExportedAt { get; set; }
        public string DefaultPrinter { get; set; }
        public int ExcludedVirtuals { get; set; }
        public List<BackedUpPrinterItem> Printers { get; set; }
        public List<StandardizedPortInfo> Ports { get; set; }
        public List<ExcludedPrinterRecord> ExcludedPrinters { get; set; }
        public List<BackupNoteItem> BackupNotes { get; set; }

        public BackupManifest()
        {
            SchemaVersion = "2.0";
            FormatVersion = 20;
            AppVersion = "2.0.2";
            PackageFolderName = string.Empty;
            SourceComputer = string.Empty;
            SourceIP = "NO_IP";
            SourceOsName = "Windows";
            IsReadOnlyBackup = true;
            ExportedAt = string.Empty;
            DefaultPrinter = string.Empty;
            Printers = new List<BackedUpPrinterItem>();
            Ports = new List<StandardizedPortInfo>();
            ExcludedPrinters = new List<ExcludedPrinterRecord>();
            BackupNotes = new List<BackupNoteItem>();
        }
    }

    public sealed class BackupExecutionResult
    {
        public bool Success { get; set; }
        public string PackageFolderName { get; set; }
        public string PackageDirectoryPath { get; set; }
        public string ManifestJsonPath { get; set; }
        public BackupManifest Manifest { get; set; }
        public string ErrorMessage { get; set; }

        public BackupExecutionResult()
        {
            PackageFolderName = string.Empty;
            PackageDirectoryPath = string.Empty;
            ManifestJsonPath = string.Empty;
            ErrorMessage = string.Empty;
        }
    }
}
