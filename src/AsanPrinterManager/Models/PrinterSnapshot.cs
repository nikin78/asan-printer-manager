using System;
using System.Collections.Generic;
using System.Globalization;

namespace AsanPrinterManager.Models
{
    public sealed class DevModeSummary
    {
        public string PaperName { get; set; }
        public short PaperSizeCode { get; set; }
        public short PaperWidthTenthsMm { get; set; }
        public short PaperLengthTenthsMm { get; set; }
        public string Orientation { get; set; }
        public int DpiX { get; set; }
        public int DpiY { get; set; }
        public string ColorMode { get; set; }
        public string DuplexMode { get; set; }
        public int Copies { get; set; }

        public DevModeSummary()
        {
            PaperName = string.Empty;
            Orientation = "Unknown";
            ColorMode = "Unknown";
            DuplexMode = "Unknown";
            Copies = 1;
        }

        public string FormatPaperDescription()
        {
            if (PaperWidthTenthsMm > 0 && PaperLengthTenthsMm > 0)
            {
                double wMm = PaperWidthTenthsMm / 10.0;
                double lMm = PaperLengthTenthsMm / 10.0;
                string dims = string.Format(CultureInfo.InvariantCulture, "{0:0.#}x{1:0.#}mm", wMm, lMm);
                if (!string.IsNullOrWhiteSpace(PaperName))
                {
                    return string.Format("{0} ({1})", PaperName, dims);
                }
                return dims;
            }
            if (!string.IsNullOrWhiteSpace(PaperName))
            {
                return PaperName;
            }
            return "Default";
        }

        public string FormatDpiDescription()
        {
            if (DpiX > 0 && DpiY > 0)
            {
                if (DpiX == DpiY)
                {
                    return string.Format("{0} dpi", DpiX);
                }
                return string.Format("{0}x{1} dpi", DpiX, DpiY);
            }
            if (DpiX > 0)
            {
                return string.Format("{0} dpi", DpiX);
            }
            return "Default";
        }
    }

    public sealed class TcpPortMetadata
    {
        public string PortName { get; set; }
        public string HostAddress { get; set; }
        public int Protocol { get; set; }
        public uint PortNumber { get; set; }
        public string QueueName { get; set; }
        public bool LprByteCounting { get; set; }
        public bool SnmpEnabled { get; set; }

        public TcpPortMetadata()
        {
            PortName = string.Empty;
            HostAddress = string.Empty;
            Protocol = 1;
            PortNumber = 9100u;
            QueueName = string.Empty;
        }
    }

    public sealed class WsdPortMetadata
    {
        public string PortName { get; set; }
        public string ExtractedIp { get; set; }
        public string ExtractedUncShare { get; set; }
        public string ExtractedModelHint { get; set; }
        public Dictionary<string, string> RawProperties { get; private set; }

        public WsdPortMetadata()
        {
            PortName = string.Empty;
            ExtractedIp = string.Empty;
            ExtractedUncShare = string.Empty;
            ExtractedModelHint = string.Empty;
            RawProperties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public sealed class RawPrinterRecord
    {
        public string Name { get; set; }
        public string DriverName { get; set; }
        public string DriverVersion { get; set; }
        public string DriverInfPath { get; set; }
        public string PortName { get; set; }
        public string ServerName { get; set; }
        public string ShareName { get; set; }
        public string Comment { get; set; }
        public string Location { get; set; }
        public string PrintProcessor { get; set; }
        public string Datatype { get; set; }
        public uint Attributes { get; set; }
        public uint Status { get; set; }
        public bool IsDefault { get; set; }
        public bool IsNetworkConnection { get; set; }
        public bool WorkOffline { get; set; }
        public int LegacyWmiStatus { get; set; }
        public bool DiscoveredViaWinSpool { get; set; }
        public bool DiscoveredViaRegistry { get; set; }
        public DevModeSummary DevMode { get; set; }
        public byte[] RawDevModeBytes { get; set; }
        public Dictionary<string, string> PrinterDriverData { get; private set; }
        public bool ReachabilityChecked { get; set; }
        public bool IsReachable { get; set; }
        public bool IsConfirmedSimplePowerOff { get; set; }

        public RawPrinterRecord()
        {
            Name = string.Empty;
            DriverName = string.Empty;
            DriverVersion = string.Empty;
            DriverInfPath = string.Empty;
            PortName = string.Empty;
            ServerName = string.Empty;
            ShareName = string.Empty;
            Comment = string.Empty;
            Location = string.Empty;
            PrintProcessor = "winprint";
            Datatype = "RAW";
            DevMode = new DevModeSummary();
            PrinterDriverData = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            IsReachable = true;
        }

        public bool IsOfflineOrErrorState()
        {
            if (WorkOffline)
            {
                return true;
            }
            if ((Attributes & WinSpoolConstants.PrinterAttributeWorkOffline) != 0u)
            {
                return true;
            }
            if ((Status & WinSpoolConstants.OfflineOrErrorStatusMask) != 0u)
            {
                return true;
            }
            if (LegacyWmiStatus == 7)
            {
                return true;
            }
            if (ReachabilityChecked && !IsReachable && !IsConfirmedSimplePowerOff)
            {
                return true;
            }
            return false;
        }
    }

    public sealed class StandardizedPortInfo
    {
        public StandardPortKind Kind { get; set; }
        public string KindCode { get; set; }
        public string OriginalPortName { get; set; }
        public string StandardizedPortName { get; set; }
        public string HostIp { get; set; }
        public string ShareUncPath { get; set; }
        public string Protocol { get; set; }
        public int PortNumber { get; set; }
        public string QueueName { get; set; }
        public bool LprByteCounting { get; set; }
        public bool SnmpEnabled { get; set; }
        public bool WasConvertedFromWsd { get; set; }
        public string ConversionNote { get; set; }

        public StandardizedPortInfo()
        {
            Kind = StandardPortKind.Unknown;
            KindCode = "UNKNOWN";
            OriginalPortName = string.Empty;
            StandardizedPortName = string.Empty;
            HostIp = string.Empty;
            ShareUncPath = string.Empty;
            Protocol = "RAW";
            PortNumber = 9100;
            QueueName = string.Empty;
            ConversionNote = string.Empty;
        }
    }

    public sealed class PrinterInventorySnapshot
    {
        public string ComputerName { get; set; }
        public string PrimaryIpAddress { get; set; }
        public string OsCaption { get; set; }
        public int OsBuild { get; set; }
        public bool IsWindows11 { get; set; }
        public string DefaultPrinterName { get; set; }
        public long ElapsedMilliseconds { get; set; }
        public List<RawPrinterRecord> Printers { get; private set; }
        public Dictionary<string, TcpPortMetadata> TcpPorts { get; private set; }
        public Dictionary<string, WsdPortMetadata> WsdPorts { get; private set; }
        public Dictionary<string, string> HostToIpHints { get; private set; }
        public HashSet<string> KnownLocalPorts { get; private set; }

        public PrinterInventorySnapshot()
        {
            ComputerName = string.Empty;
            PrimaryIpAddress = "NO_IP";
            OsCaption = "Windows";
            DefaultPrinterName = string.Empty;
            Printers = new List<RawPrinterRecord>();
            TcpPorts = new Dictionary<string, TcpPortMetadata>(StringComparer.OrdinalIgnoreCase);
            WsdPorts = new Dictionary<string, WsdPortMetadata>(StringComparer.OrdinalIgnoreCase);
            HostToIpHints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            KnownLocalPorts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }
}
