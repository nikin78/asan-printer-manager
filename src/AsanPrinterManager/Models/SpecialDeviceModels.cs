using System;
using System.Collections.Generic;

namespace AsanPrinterManager.Models
{
    public sealed class SpecialClassificationResult
    {
        public DeviceTier Tier { get; set; }
        public string SpecialSubType { get; set; }
        public string DisplayLabel { get; set; }
        public ZebraDriverGeneration ZebraGeneration { get; set; }
        public string ExpectedZebraExtension { get; set; }
        public bool ExcludeAutoRestore { get; set; }

        public SpecialClassificationResult()
        {
            Tier = DeviceTier.Standard;
            SpecialSubType = "STANDARD";
            DisplayLabel = "일반 프린터";
            ZebraGeneration = ZebraDriverGeneration.Unknown;
            ExpectedZebraExtension = string.Empty;
        }
    }

    public sealed class ZebraSettingFileInfo
    {
        public string FullPath { get; set; }
        public string FileName { get; set; }
        public string Extension { get; set; }
        public ZebraDriverGeneration ImpliedGeneration { get; set; }

        public ZebraSettingFileInfo()
        {
            FullPath = string.Empty;
            FileName = string.Empty;
            Extension = string.Empty;
            ImpliedGeneration = ZebraDriverGeneration.Unknown;
        }
    }

    public sealed class ZebraStepItem
    {
        public int StepNumber { get; set; }
        public string Title { get; set; }
        public string MenuPath { get; set; }
        public string ActionInstruction { get; set; }
        public bool RequiresApplyClick { get; set; }

        public ZebraStepItem()
        {
            Title = string.Empty;
            MenuPath = string.Empty;
            ActionInstruction = string.Empty;
        }
    }

    public sealed class SpecialDisplayCardModel
    {
        public string PrinterName { get; set; }
        public string DriverName { get; set; }
        public string PortDescription { get; set; }
        public string CategoryLabel { get; set; }
        public string PaperSizeSummary { get; set; }
        public string OrientationSummary { get; set; }
        public string DpiSummary { get; set; }
        public string ColorSummary { get; set; }
        public string NoticeMessage { get; set; }
        public Dictionary<string, string> DriverDataItems { get; set; }

        public SpecialDisplayCardModel()
        {
            PrinterName = string.Empty;
            DriverName = string.Empty;
            PortDescription = string.Empty;
            CategoryLabel = string.Empty;
            PaperSizeSummary = string.Empty;
            OrientationSummary = string.Empty;
            DpiSummary = string.Empty;
            ColorSummary = string.Empty;
            NoticeMessage = string.Empty;
            DriverDataItems = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public sealed class ZebraRestorePlan
    {
        public string PrinterName { get; set; }
        public string DriverName { get; set; }
        public DeviceTier EffectiveTier { get; set; }
        public bool FellBackToDisplayOnly { get; set; }
        public bool IsDriverPreInstalled { get; set; }
        public string MatchedInstalledDriverName { get; set; }
        public ZebraDriverGeneration DriverGeneration { get; set; }
        public string SettingFilePath { get; set; }
        public string SettingFileExtension { get; set; }
        public string PrintUiOpenArguments { get; set; }
        public List<ZebraStepItem> Steps { get; set; }
        public SpecialDisplayCardModel DisplayCard { get; set; }

        public ZebraRestorePlan()
        {
            PrinterName = string.Empty;
            DriverName = string.Empty;
            EffectiveTier = DeviceTier.SpecialSemiAuto;
            MatchedInstalledDriverName = string.Empty;
            DriverGeneration = ZebraDriverGeneration.Unknown;
            SettingFilePath = string.Empty;
            SettingFileExtension = string.Empty;
            PrintUiOpenArguments = string.Empty;
            Steps = new List<ZebraStepItem>();
        }
    }

    public sealed class UsbPromotionResult
    {
        public bool RescanExecuted { get; set; }
        public bool Promoted { get; set; }
        public string PromotedPrinterName { get; set; }
        public string PromotedUsbPortName { get; set; }
        public int PollAttempts { get; set; }
        public long ElapsedMilliseconds { get; set; }
        public bool RequiresManualReplug { get; set; }
        public string SummaryMessage { get; set; }

        public UsbPromotionResult()
        {
            PromotedPrinterName = string.Empty;
            PromotedUsbPortName = string.Empty;
            SummaryMessage = string.Empty;
        }
    }
}
