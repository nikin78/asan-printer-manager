using System;

namespace AsanPrinterManager.Models
{
    public enum DeviceTier
    {
        Standard = 0,
        SpecialSemiAuto = 1,
        SpecialDisplayOnly = 2
    }

    public enum StandardPortKind
    {
        Unknown = 0,
        Usb = 1,
        TcpIp = 2,
        SharedUnc = 3
    }

    public enum VendorPriority
    {
        Kyocera = 1,
        Samsung = 2,
        Other = 3
    }

    public enum ZebraDriverGeneration
    {
        Unknown = 0,
        V5 = 5,
        V8 = 8,
        V10 = 10
    }

    public enum ExclusionReasonCode
    {
        None = 0,
        VirtualPrinterOrPort = 1,
        UnconvertiblePort = 2,
        OfflineNonUsbPrinter = 3
    }

    public static class WinSpoolConstants
    {
        public const uint PrinterEnumLocal = 0x00000002u;
        public const uint PrinterEnumConnections = 0x00000004u;

        public const uint PrinterAttributeNetwork = 0x00000010u;
        public const uint PrinterAttributeLocal = 0x00000040u;
        public const uint PrinterAttributeWorkOffline = 0x00000400u;
        public const uint PrinterAttributeEnableBidi = 0x00000800u;

        public const uint PrinterStatusPaused = 0x00000001u;
        public const uint PrinterStatusError = 0x00000002u;
        public const uint PrinterStatusOffline = 0x00000080u;
        public const uint PrinterStatusNotAvailable = 0x00001000u;
        public const uint PrinterStatusServerUnknown = 0x00800000u;

        public const uint OfflineOrErrorStatusMask =
            PrinterStatusError |
            PrinterStatusOffline |
            PrinterStatusNotAvailable |
            PrinterStatusServerUnknown;
    }
}
