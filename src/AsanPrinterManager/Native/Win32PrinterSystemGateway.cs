using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using AsanPrinterManager.Abstractions;
using AsanPrinterManager.Configuration;
using AsanPrinterManager.Models;
using AsanPrinterManager.Utilities;

namespace AsanPrinterManager.Native
{
    /// <summary>
    /// Production Windows 10/11 gateway combining Win32 winspool.drv + direct Registry queries.
    /// CaptureSnapshot() is 100% Read-Only (zero Spooler, registry, or printer mutations).
    /// </summary>
    public sealed class Win32PrinterSystemGateway :
        IReadOnlyPrinterProbe,
        IPrinterRestoreGateway,
        ISpoolerController,
        IProcessRunner
    {
        private const string NtPrintersRegPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Print\Printers";
        private const string SystemPrintersRegPath = @"SYSTEM\CurrentControlSet\Control\Print\Printers";
        private const string NtPortsRegPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Ports";
        private const string MonitorsRootRegPath = @"SYSTEM\CurrentControlSet\Control\Print\Monitors";
        private const string TcpMonitorPortsRegPath = @"SYSTEM\CurrentControlSet\Control\Print\Monitors\Standard TCP/IP Port\Ports";
        private const string WsdMonitorPortsRegPath = @"SYSTEM\CurrentControlSet\Control\Print\Monitors\WSD Port\Ports";
        private const string DriversX64RegPath = @"SYSTEM\CurrentControlSet\Control\Print\Environments\Windows x64\Drivers";
        private const string DriversX86RegPath = @"SYSTEM\CurrentControlSet\Control\Print\Environments\Windows NT x86\Drivers";

        private readonly AppRuntimeConfig _config;
        private readonly IExecutionLogger _logger;

        public Win32PrinterSystemGateway(AppRuntimeConfig config, IExecutionLogger logger)
        {
            _config = config ?? new AppRuntimeConfig();
            _logger = logger;
        }

        // ====================================================================
        // [IReadOnlyPrinterProbe] 100% Read-Only Win32 + Registry Dual Query
        // ====================================================================
        public PrinterInventorySnapshot CaptureSnapshot()
        {
            Stopwatch sw = Stopwatch.StartNew();
            PrinterInventorySnapshot snapshot = new PrinterInventorySnapshot();
            snapshot.ComputerName = Environment.MachineName ?? "UNKNOWN_PC";
            snapshot.PrimaryIpAddress = DetectPrimaryLocalIpv4();
            PopulateOsVersionReadOnly(snapshot);
            snapshot.DefaultPrinterName = GetDefaultPrinterReadOnly();

            ReadKnownLocalPortsReadOnly(snapshot.KnownLocalPorts);
            ReadTcpPortsFromRegistryReadOnly(snapshot.TcpPorts, snapshot.HostToIpHints);

            Dictionary<string, string> driverInfByName;
            Dictionary<string, string> driverVerByName;
            ReadInstalledDriversMetadataReadOnly(out driverInfByName, out driverVerByName);

            Dictionary<string, RawPrinterRecord> mergedByName =
                new Dictionary<string, RawPrinterRecord>(StringComparer.OrdinalIgnoreCase);

            // Pass 1: Win32 winspool.drv EnumPrinters(Level 2) + GetPrinter(Level 2/8) + GetPrinterDriver(Level 3)
            EnumPrintersViaWinSpoolReadOnly(mergedByName, snapshot.DefaultPrinterName, driverInfByName, driverVerByName);

            // Pass 2: Dual Registry query (Windows NT\CurrentVersion\Print\Printers + Control\Print\Printers + HKCU\Printers\Connections)
            MergePrintersFromRegistryKeyReadOnly(Registry.LocalMachine, NtPrintersRegPath, mergedByName, snapshot.DefaultPrinterName, driverInfByName, driverVerByName);
            MergePrintersFromRegistryKeyReadOnly(Registry.LocalMachine, SystemPrintersRegPath, mergedByName, snapshot.DefaultPrinterName, driverInfByName, driverVerByName);
            MergePerUserConnectionsReadOnly(mergedByName, snapshot.DefaultPrinterName);

            // Pass 3: Read-Only WSD metadata resolution for any WSD-* ports discovered
            PopulateWsdMetadataReadOnly(mergedByName.Values, snapshot.WsdPorts);

            foreach (RawPrinterRecord record in mergedByName.Values)
            {
                snapshot.Printers.Add(record);
            }

            sw.Stop();
            snapshot.ElapsedMilliseconds = sw.ElapsedMilliseconds;
            return snapshot;
        }

        private static void EnumPrintersViaWinSpoolReadOnly(
            Dictionary<string, RawPrinterRecord> map,
            string defaultPrinter,
            Dictionary<string, string> driverInfByName,
            Dictionary<string, string> driverVerByName)
        {
            uint flags = WinSpoolConstants.PrinterEnumLocal | WinSpoolConstants.PrinterEnumConnections;
            uint needed;
            uint returned;
            WinSpoolNative.EnumPrinters(flags, null, 2u, IntPtr.Zero, 0u, out needed, out returned);
            if (needed == 0u)
            {
                return;
            }

            uint allocBytes = needed + 4096u;
            IntPtr buffer = Marshal.AllocHGlobal((int)allocBytes);
            try
            {
                if (!WinSpoolNative.EnumPrinters(flags, null, 2u, buffer, allocBytes, out needed, out returned) || returned == 0u)
                {
                    return;
                }

                int structSize = Marshal.SizeOf(typeof(WinSpoolNative.PRINTER_INFO_2));
                long baseAddr = buffer.ToInt64();
                for (uint i = 0u; i < returned; i++)
                {
                    IntPtr itemPtr = new IntPtr(baseAddr + ((long)i * structSize));
                    WinSpoolNative.PRINTER_INFO_2 p2 =
                        (WinSpoolNative.PRINTER_INFO_2)Marshal.PtrToStructure(itemPtr, typeof(WinSpoolNative.PRINTER_INFO_2));

                    if (string.IsNullOrWhiteSpace(p2.pPrinterName))
                    {
                        continue;
                    }

                    RawPrinterRecord rec = new RawPrinterRecord();
                    rec.Name = p2.pPrinterName.Trim();
                    rec.ServerName = p2.pServerName ?? string.Empty;
                    rec.ShareName = p2.pShareName ?? string.Empty;
                    rec.PortName = p2.pPortName ?? string.Empty;
                    rec.DriverName = p2.pDriverName ?? string.Empty;
                    rec.Comment = p2.pComment ?? string.Empty;
                    rec.Location = p2.pLocation ?? string.Empty;
                    rec.PrintProcessor = string.IsNullOrEmpty(p2.pPrintProcessor) ? "winprint" : p2.pPrintProcessor;
                    rec.Datatype = string.IsNullOrEmpty(p2.pDatatype) ? "RAW" : p2.pDatatype;
                    rec.Attributes = p2.Attributes;
                    rec.Status = p2.Status;
                    rec.IsDefault = !string.IsNullOrEmpty(defaultPrinter) &&
                                    string.Equals(rec.Name, defaultPrinter, StringComparison.OrdinalIgnoreCase);
                    rec.IsNetworkConnection = ((p2.Attributes & WinSpoolConstants.PrinterAttributeNetwork) != 0u) ||
                                              rec.Name.StartsWith(@"\\", StringComparison.Ordinal);
                    rec.WorkOffline = (p2.Attributes & WinSpoolConstants.PrinterAttributeWorkOffline) != 0u;
                    rec.DiscoveredViaWinSpool = true;

                    if (p2.pDevMode != IntPtr.Zero)
                    {
                        byte[] dmBytes = DevModeParser.CopyFromUnmanagedPointer(p2.pDevMode);
                        if (dmBytes != null)
                        {
                            rec.RawDevModeBytes = dmBytes;
                            rec.DevMode = DevModeParser.ParseSummary(dmBytes);
                        }
                    }

                    EnrichViaGetPrinterAndDriverReadOnly(rec);

                    string inf;
                    if (string.IsNullOrEmpty(rec.DriverInfPath) && !string.IsNullOrEmpty(rec.DriverName) &&
                        driverInfByName.TryGetValue(rec.DriverName, out inf))
                    {
                        rec.DriverInfPath = inf;
                    }
                    string ver;
                    if (string.IsNullOrEmpty(rec.DriverVersion) && !string.IsNullOrEmpty(rec.DriverName) &&
                        driverVerByName.TryGetValue(rec.DriverName, out ver))
                    {
                        rec.DriverVersion = ver;
                    }

                    map[rec.Name] = rec;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static void EnrichViaGetPrinterAndDriverReadOnly(RawPrinterRecord rec)
        {
            IntPtr hPrinter = IntPtr.Zero;
            try
            {
                // DesiredAccess = 0 (default read-only access) - zero mutation rights requested!
                if (!WinSpoolNative.OpenPrinter(rec.Name, out hPrinter, IntPtr.Zero) || hPrinter == IntPtr.Zero)
                {
                    return;
                }

                // Level 2 enrichment if EnumPrinters omitted pDevMode
                if (rec.RawDevModeBytes == null)
                {
                    byte[] l2Dm = QueryGetPrinterLevel2DevModeReadOnly(hPrinter);
                    if (l2Dm != null)
                    {
                        rec.RawDevModeBytes = l2Dm;
                        rec.DevMode = DevModeParser.ParseSummary(l2Dm);
                    }
                }

                // Level 8 global default DEVMODE fallback (especially important on Windows 11 v4 drivers)
                if (rec.RawDevModeBytes == null)
                {
                    byte[] l8Dm = QueryGetPrinterLevel8DevModeReadOnly(hPrinter);
                    if (l8Dm != null)
                    {
                        rec.RawDevModeBytes = l8Dm;
                        rec.DevMode = DevModeParser.ParseSummary(l8Dm);
                    }
                }

                // GetPrinterDriver(Level 3) read-only inspection
                uint drvNeeded;
                WinSpoolNative.GetPrinterDriver(hPrinter, null, 3u, IntPtr.Zero, 0u, out drvNeeded);
                if (drvNeeded > 0u && drvNeeded < 262144u)
                {
                    IntPtr drvBuf = Marshal.AllocHGlobal((int)drvNeeded);
                    try
                    {
                        if (WinSpoolNative.GetPrinterDriver(hPrinter, null, 3u, drvBuf, drvNeeded, out drvNeeded))
                        {
                            WinSpoolNative.DRIVER_INFO_3 d3 =
                                (WinSpoolNative.DRIVER_INFO_3)Marshal.PtrToStructure(drvBuf, typeof(WinSpoolNative.DRIVER_INFO_3));
                            if (string.IsNullOrEmpty(rec.DriverName) && !string.IsNullOrEmpty(d3.pName))
                            {
                                rec.DriverName = d3.pName;
                            }
                            if (string.IsNullOrEmpty(rec.DriverVersion) && !string.IsNullOrEmpty(d3.pDriverPath) && File.Exists(d3.pDriverPath))
                            {
                                try
                                {
                                    FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(d3.pDriverPath);
                                    if (!string.IsNullOrWhiteSpace(fvi.FileVersion))
                                    {
                                        rec.DriverVersion = fvi.FileVersion.Trim();
                                    }
                                }
                                catch
                                {
                                }
                            }
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(drvBuf);
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (hPrinter != IntPtr.Zero)
                {
                    WinSpoolNative.ClosePrinter(hPrinter);
                }
            }
        }

        private static byte[] QueryGetPrinterLevel2DevModeReadOnly(IntPtr hPrinter)
        {
            uint needed;
            WinSpoolNative.GetPrinter(hPrinter, 2u, IntPtr.Zero, 0u, out needed);
            if (needed == 0u || needed > 1048576u)
            {
                return null;
            }
            IntPtr buf = Marshal.AllocHGlobal((int)needed);
            try
            {
                if (WinSpoolNative.GetPrinter(hPrinter, 2u, buf, needed, out needed))
                {
                    WinSpoolNative.PRINTER_INFO_2 p2 =
                        (WinSpoolNative.PRINTER_INFO_2)Marshal.PtrToStructure(buf, typeof(WinSpoolNative.PRINTER_INFO_2));
                    if (p2.pDevMode != IntPtr.Zero)
                    {
                        return DevModeParser.CopyFromUnmanagedPointer(p2.pDevMode);
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
            return null;
        }

        private static byte[] QueryGetPrinterLevel8DevModeReadOnly(IntPtr hPrinter)
        {
            uint needed;
            WinSpoolNative.GetPrinter(hPrinter, 8u, IntPtr.Zero, 0u, out needed);
            if (needed == 0u || needed > 1048576u)
            {
                return null;
            }
            IntPtr buf = Marshal.AllocHGlobal((int)needed);
            try
            {
                if (WinSpoolNative.GetPrinter(hPrinter, 8u, buf, needed, out needed))
                {
                    WinSpoolNative.PRINTER_INFO_8 p8 =
                        (WinSpoolNative.PRINTER_INFO_8)Marshal.PtrToStructure(buf, typeof(WinSpoolNative.PRINTER_INFO_8));
                    if (p8.pDevMode != IntPtr.Zero)
                    {
                        return DevModeParser.CopyFromUnmanagedPointer(p8.pDevMode);
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
            return null;
        }

        private static void MergePrintersFromRegistryKeyReadOnly(
            RegistryKey hive,
            string subKeyPath,
            Dictionary<string, RawPrinterRecord> map,
            string defaultPrinter,
            Dictionary<string, string> driverInfByName,
            Dictionary<string, string> driverVerByName)
        {
            try
            {
                using (RegistryKey root = hive.OpenSubKey(subKeyPath, false))
                {
                    if (root == null)
                    {
                        return;
                    }
                    string[] names = root.GetSubKeyNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        string printerName = names[i];
                        if (string.IsNullOrWhiteSpace(printerName))
                        {
                            continue;
                        }
                        using (RegistryKey pk = root.OpenSubKey(printerName, false))
                        {
                            if (pk == null)
                            {
                                continue;
                            }

                            RawPrinterRecord rec;
                            if (!map.TryGetValue(printerName, out rec))
                            {
                                rec = new RawPrinterRecord();
                                rec.Name = printerName;
                                rec.IsDefault = !string.IsNullOrEmpty(defaultPrinter) &&
                                                string.Equals(printerName, defaultPrinter, StringComparison.OrdinalIgnoreCase);
                                rec.IsNetworkConnection = printerName.StartsWith(@"\\", StringComparison.Ordinal);
                                map[printerName] = rec;
                            }
                            rec.DiscoveredViaRegistry = true;

                            string regDrv = Convert.ToString(pk.GetValue("Printer Driver", string.Empty));
                            string regPort = Convert.ToString(pk.GetValue("Port", string.Empty));
                            string regShare = Convert.ToString(pk.GetValue("Share Name", string.Empty));
                            object regAttrObj = pk.GetValue("Attributes", null);

                            if (string.IsNullOrEmpty(rec.DriverName) && !string.IsNullOrWhiteSpace(regDrv))
                            {
                                rec.DriverName = regDrv.Trim();
                            }
                            if (string.IsNullOrEmpty(rec.PortName) && !string.IsNullOrWhiteSpace(regPort))
                            {
                                rec.PortName = regPort.Trim();
                            }
                            if (string.IsNullOrEmpty(rec.ShareName) && !string.IsNullOrWhiteSpace(regShare))
                            {
                                rec.ShareName = regShare.Trim();
                            }
                            // Registry "Status" (e.g. 0x00000180) is an internal spooler object flag, NOT Win32 PRINTER_STATUS_*.
                            // Never map registry "Status" onto rec.Status (0x80 collides with PRINTER_STATUS_OFFLINE).
                            if (!rec.DiscoveredViaWinSpool && rec.Attributes == 0u && regAttrObj != null)
                            {
                                rec.Attributes = PrinterAttributeBitwise.FromRegDwordValue(regAttrObj);
                                rec.WorkOffline = (rec.Attributes & WinSpoolConstants.PrinterAttributeWorkOffline) != 0u;
                            }

                            if (rec.RawDevModeBytes == null)
                            {
                                byte[] regDm = pk.GetValue("Default DevMode", null) as byte[];
                                if (regDm != null && regDm.Length >= 102)
                                {
                                    rec.RawDevModeBytes = regDm;
                                    rec.DevMode = DevModeParser.ParseSummary(regDm);
                                }
                            }

                            string inf;
                            if (string.IsNullOrEmpty(rec.DriverInfPath) && !string.IsNullOrEmpty(rec.DriverName) &&
                                driverInfByName.TryGetValue(rec.DriverName, out inf))
                            {
                                rec.DriverInfPath = inf;
                            }
                            string ver;
                            if (string.IsNullOrEmpty(rec.DriverVersion) && !string.IsNullOrEmpty(rec.DriverName) &&
                                driverVerByName.TryGetValue(rec.DriverName, out ver))
                            {
                                rec.DriverVersion = ver;
                            }

                            ReadPrinterDriverDataSubKeyReadOnly(pk, rec.PrinterDriverData);
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static void ReadPrinterDriverDataSubKeyReadOnly(RegistryKey printerKey, Dictionary<string, string> target)
        {
            try
            {
                using (RegistryKey ddKey = printerKey.OpenSubKey("PrinterDriverData", false))
                {
                    if (ddKey == null)
                    {
                        return;
                    }
                    string[] valueNames = ddKey.GetValueNames();
                    int limit = Math.Min(valueNames.Length, 48);
                    for (int i = 0; i < limit; i++)
                    {
                        string vn = valueNames[i];
                        if (string.IsNullOrWhiteSpace(vn) || target.ContainsKey(vn))
                        {
                            continue;
                        }
                        object val = ddKey.GetValue(vn, null);
                        if (val == null)
                        {
                            continue;
                        }
                        if (val is byte[])
                        {
                            byte[] bytes = (byte[])val;
                            if (bytes.Length <= 32)
                            {
                                target[vn] = BitConverter.ToString(bytes);
                            }
                        }
                        else if (val is string[])
                        {
                            target[vn] = string.Join(", ", (string[])val);
                        }
                        else
                        {
                            string s = Convert.ToString(val);
                            if (!string.IsNullOrWhiteSpace(s) && s.Length <= 200)
                            {
                                target[vn] = s.Trim();
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static void MergePerUserConnectionsReadOnly(Dictionary<string, RawPrinterRecord> map, string defaultPrinter)
        {
            try
            {
                using (RegistryKey connRoot = Registry.CurrentUser.OpenSubKey(@"Printers\Connections", false))
                {
                    if (connRoot == null)
                    {
                        return;
                    }
                    string[] subNames = connRoot.GetSubKeyNames();
                    for (int i = 0; i < subNames.Length; i++)
                    {
                        string rawKey = subNames[i];
                        if (string.IsNullOrWhiteSpace(rawKey))
                        {
                            continue;
                        }
                        string trimmedCommas = rawKey.TrimStart(',');
                        string unc = @"\\" + trimmedCommas.Replace(',', '\\');
                        string host;
                        string share;
                        if (!NetworkAddressHelper.TryParseUncShare(unc, out host, out share))
                        {
                            continue;
                        }

                        if (!map.ContainsKey(unc))
                        {
                            RawPrinterRecord rec = new RawPrinterRecord();
                            rec.Name = unc;
                            rec.PortName = unc;
                            rec.ServerName = @"\\" + host;
                            rec.ShareName = share;
                            rec.Attributes = WinSpoolConstants.PrinterAttributeNetwork;
                            rec.IsNetworkConnection = true;
                            rec.DiscoveredViaRegistry = true;
                            rec.IsDefault = !string.IsNullOrEmpty(defaultPrinter) &&
                                            string.Equals(unc, defaultPrinter, StringComparison.OrdinalIgnoreCase);
                            map[unc] = rec;
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static void ReadKnownLocalPortsReadOnly(HashSet<string> target)
        {
            try
            {
                using (RegistryKey portsKey = Registry.LocalMachine.OpenSubKey(NtPortsRegPath, false))
                {
                    if (portsKey == null)
                    {
                        return;
                    }
                    string[] names = portsKey.GetValueNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        string n = (names[i] ?? string.Empty).Trim();
                        if (!string.IsNullOrEmpty(n))
                        {
                            target.Add(n);
                            target.Add(n.TrimEnd(':'));
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static readonly string[] MonitorHostValueNames = new string[]
        {
            "HostName",
            "IPAddress",
            "PrinterHostAddress",
            "HostAddress",
            "Host",
            "IP",
            "Server Name",
            "ServerName",
            "Server",
            "TargetAddress"
        };

        private static void ReadTcpPortsFromRegistryReadOnly(
            Dictionary<string, TcpPortMetadata> tcpPorts,
            Dictionary<string, string> hostToIpHints)
        {
            // 1. Standard TCP/IP Port monitor (primary)
            ReadMonitorPortsKeyReadOnly(TcpMonitorPortsRegPath, false, tcpPorts, hostToIpHints);

            // 2. Vendor & LPR TCP/IP port monitors (Kyocera, Samsung, HP, Canon, LPR Port, etc.)
            try
            {
                using (RegistryKey monitorsRoot = Registry.LocalMachine.OpenSubKey(MonitorsRootRegPath, false))
                {
                    if (monitorsRoot == null)
                    {
                        return;
                    }
                    string[] monitorNames = monitorsRoot.GetSubKeyNames();
                    for (int i = 0; i < monitorNames.Length; i++)
                    {
                        string monName = monitorNames[i];
                        if (string.IsNullOrWhiteSpace(monName))
                        {
                            continue;
                        }
                        if (string.Equals(monName, "Standard TCP/IP Port", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(monName, "WSD Port", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        bool isLprMonitor = monName.IndexOf("LPR", StringComparison.OrdinalIgnoreCase) >= 0;
                        string portsSubPath = MonitorsRootRegPath + "\\" + monName + "\\Ports";
                        ReadMonitorPortsKeyReadOnly(portsSubPath, isLprMonitor, tcpPorts, hostToIpHints);
                    }
                }
            }
            catch
            {
            }
        }

        private static void ReadMonitorPortsKeyReadOnly(
            string portsRegPath,
            bool defaultLprProtocol,
            Dictionary<string, TcpPortMetadata> tcpPorts,
            Dictionary<string, string> hostToIpHints)
        {
            try
            {
                using (RegistryKey root = Registry.LocalMachine.OpenSubKey(portsRegPath, false))
                {
                    if (root == null)
                    {
                        return;
                    }
                    string[] subNames = root.GetSubKeyNames();
                    for (int i = 0; i < subNames.Length; i++)
                    {
                        string portName = subNames[i];
                        if (string.IsNullOrWhiteSpace(portName))
                        {
                            continue;
                        }
                        if (tcpPorts.ContainsKey(portName))
                        {
                            continue;
                        }
                        using (RegistryKey pk = root.OpenSubKey(portName, false))
                        {
                            if (pk == null)
                            {
                                continue;
                            }

                            string hostName = Convert.ToString(pk.GetValue("HostName", string.Empty)).Trim();
                            string ipAddr = Convert.ToString(pk.GetValue("IPAddress", string.Empty)).Trim();
                            string effectiveHost = string.Empty;

                            for (int h = 0; h < MonitorHostValueNames.Length; h++)
                            {
                                string candidate = Convert.ToString(pk.GetValue(MonitorHostValueNames[h], string.Empty)).Trim();
                                if (!string.IsNullOrEmpty(candidate))
                                {
                                    effectiveHost = candidate;
                                    if (NetworkAddressHelper.IsUsableIPv4(candidate))
                                    {
                                        break;
                                    }
                                }
                            }

                            string lprQueueFromPortName = string.Empty;
                            int colonIdx = portName.IndexOf(':');
                            if (colonIdx > 0 && colonIdx < portName.Length - 1)
                            {
                                string leftPart = portName.Substring(0, colonIdx).Trim();
                                if (NetworkAddressHelper.IsUsableIPv4(leftPart))
                                {
                                    if (string.IsNullOrEmpty(effectiveHost))
                                    {
                                        effectiveHost = leftPart;
                                    }
                                    lprQueueFromPortName = portName.Substring(colonIdx + 1).Trim();
                                }
                            }

                            if (string.IsNullOrEmpty(effectiveHost))
                            {
                                string fromPort = NetworkAddressHelper.ExtractFirstUsableIPv4(portName, false);
                                if (!string.IsNullOrEmpty(fromPort))
                                {
                                    effectiveHost = fromPort;
                                }
                            }

                            if (string.IsNullOrEmpty(effectiveHost))
                            {
                                continue;
                            }

                            int proto = defaultLprProtocol || !string.IsNullOrEmpty(lprQueueFromPortName) ? 2 : 1;
                            object protoObj = pk.GetValue("Protocol", null);
                            if (protoObj != null)
                            {
                                int parsedProto;
                                if (int.TryParse(Convert.ToString(protoObj), out parsedProto) && (parsedProto == 1 || parsedProto == 2))
                                {
                                    proto = parsedProto;
                                }
                            }

                            uint portNumber = proto == 2 ? 515u : 9100u;
                            object pNumObj = pk.GetValue("PortNumber", pk.GetValue("Port Number", null));
                            if (pNumObj != null)
                            {
                                uint parsedNum = PrinterAttributeBitwise.FromRegDwordValue(pNumObj);
                                if (parsedNum > 0u)
                                {
                                    portNumber = parsedNum;
                                }
                            }

                            string queue = Convert.ToString(pk.GetValue("Queue", pk.GetValue("Printer Name", string.Empty))).Trim();
                            if (string.IsNullOrEmpty(queue) && !string.IsNullOrEmpty(lprQueueFromPortName))
                            {
                                queue = lprQueueFromPortName;
                            }
                            uint byteCnt = PrinterAttributeBitwise.FromRegDwordValue(
                                pk.GetValue("LPR Byte Counting", pk.GetValue("EnableBannerPage", 0)));
                            uint snmp = PrinterAttributeBitwise.FromRegDwordValue(pk.GetValue("SNMP Enabled", 0));

                            TcpPortMetadata meta = new TcpPortMetadata();
                            meta.PortName = portName;
                            meta.HostAddress = effectiveHost;
                            meta.Protocol = proto == 2 ? 2 : 1;
                            meta.PortNumber = portNumber;
                            meta.QueueName = queue;
                            meta.LprByteCounting = byteCnt != 0u;
                            meta.SnmpEnabled = snmp != 0u;
                            tcpPorts[portName] = meta;

                            string trimmedNoColon = portName.TrimEnd(':');
                            if (!string.IsNullOrEmpty(trimmedNoColon) && !tcpPorts.ContainsKey(trimmedNoColon))
                            {
                                tcpPorts[trimmedNoColon] = meta;
                            }

                            if (!string.IsNullOrEmpty(hostName) && NetworkAddressHelper.IsUsableIPv4(ipAddr))
                            {
                                hostToIpHints[hostName] = ipAddr;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static void ReadInstalledDriversMetadataReadOnly(
            out Dictionary<string, string> infByDriver,
            out Dictionary<string, string> verByDriver)
        {
            infByDriver = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            verByDriver = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            string[] envPaths = new string[] { DriversX64RegPath, DriversX86RegPath };
            for (int e = 0; e < envPaths.Length; e++)
            {
                try
                {
                    using (RegistryKey envKey = Registry.LocalMachine.OpenSubKey(envPaths[e], false))
                    {
                        if (envKey == null)
                        {
                            continue;
                        }
                        string[] verBuckets = envKey.GetSubKeyNames();
                        for (int v = 0; v < verBuckets.Length; v++)
                        {
                            if (!verBuckets[v].StartsWith("Version-", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }
                            using (RegistryKey bucketKey = envKey.OpenSubKey(verBuckets[v], false))
                            {
                                if (bucketKey == null)
                                {
                                    continue;
                                }
                                string[] drvNames = bucketKey.GetSubKeyNames();
                                for (int d = 0; d < drvNames.Length; d++)
                                {
                                    string dName = drvNames[d];
                                    if (string.IsNullOrWhiteSpace(dName))
                                    {
                                        continue;
                                    }
                                    using (RegistryKey dk = bucketKey.OpenSubKey(dName, false))
                                    {
                                        if (dk == null)
                                        {
                                            continue;
                                        }
                                        string inf = Convert.ToString(dk.GetValue("InfPath", string.Empty)).Trim();
                                        string ver = Convert.ToString(dk.GetValue("DriverVersion", string.Empty)).Trim();
                                        if (!string.IsNullOrEmpty(inf) && !infByDriver.ContainsKey(dName))
                                        {
                                            infByDriver[dName] = inf;
                                        }
                                        if (!string.IsNullOrEmpty(ver) && !verByDriver.ContainsKey(dName))
                                        {
                                            verByDriver[dName] = ver;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch
                {
                }
            }
        }

        private static void PopulateWsdMetadataReadOnly(
            IEnumerable<RawPrinterRecord> printers,
            Dictionary<string, WsdPortMetadata> wsdPorts)
        {
            List<RawPrinterRecord> wsdPrinters = new List<RawPrinterRecord>();
            foreach (RawPrinterRecord p in printers)
            {
                if (!string.IsNullOrWhiteSpace(p.PortName) &&
                    p.PortName.StartsWith("WSD", StringComparison.OrdinalIgnoreCase))
                {
                    wsdPrinters.Add(p);
                }
            }
            if (wsdPrinters.Count == 0)
            {
                return;
            }

            List<Dictionary<string, string>> enumEntries = LoadWsdEnumRegistryEntriesReadOnly();

            for (int i = 0; i < wsdPrinters.Count; i++)
            {
                RawPrinterRecord p = wsdPrinters[i];
                if (wsdPorts.ContainsKey(p.PortName))
                {
                    continue;
                }

                WsdPortMetadata meta = new WsdPortMetadata();
                meta.PortName = p.PortName;

                try
                {
                    using (RegistryKey wk = Registry.LocalMachine.OpenSubKey(WsdMonitorPortsRegPath + "\\" + p.PortName, false))
                    {
                        if (wk != null)
                        {
                            string[] valNames = wk.GetValueNames();
                            for (int v = 0; v < valNames.Length; v++)
                            {
                                string vn = valNames[v];
                                string vv = Convert.ToString(wk.GetValue(vn, string.Empty));
                                if (!string.IsNullOrWhiteSpace(vv))
                                {
                                    meta.RawProperties[vn] = vv;
                                }
                            }
                        }
                    }
                }
                catch
                {
                }

                string ip = NetworkAddressHelper.ExtractIpFromWsdProperties(meta.RawProperties);
                string unc = NetworkAddressHelper.ExtractUncFromWsdProperties(meta.RawProperties);

                if (string.IsNullOrEmpty(ip) && string.IsNullOrEmpty(unc))
                {
                    MatchWsdEnumEntries(p.PortName, p.Name, enumEntries, out ip, out unc);
                }

                meta.ExtractedIp = ip ?? string.Empty;
                meta.ExtractedUncShare = unc ?? string.Empty;
                wsdPorts[p.PortName] = meta;
            }
        }

        private static List<Dictionary<string, string>> LoadWsdEnumRegistryEntriesReadOnly()
        {
            List<Dictionary<string, string>> entries = new List<Dictionary<string, string>>();
            string[] roots = new string[]
            {
                @"SYSTEM\CurrentControlSet\Enum\SWD\PRINTENUM",
                @"SYSTEM\CurrentControlSet\Enum\SWD\DAFWSDProvider",
                @"SYSTEM\CurrentControlSet\Enum\UMB\UMB"
            };

            for (int r = 0; r < roots.Length; r++)
            {
                try
                {
                    using (RegistryKey root = Registry.LocalMachine.OpenSubKey(roots[r], false))
                    {
                        if (root == null)
                        {
                            continue;
                        }
                        string[] subNames = root.GetSubKeyNames();
                        for (int s = 0; s < subNames.Length; s++)
                        {
                            using (RegistryKey sk = root.OpenSubKey(subNames[s], false))
                            {
                                if (sk == null)
                                {
                                    continue;
                                }
                                Dictionary<string, string> props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                                props["__KeyName"] = subNames[s];
                                CopyRegistryValuesAsStrings(sk, string.Empty, props);
                                using (RegistryKey dpk = sk.OpenSubKey("Device Parameters", false))
                                {
                                    if (dpk != null)
                                    {
                                        CopyRegistryValuesAsStrings(dpk, "DP_", props);
                                    }
                                }
                                entries.Add(props);
                            }
                        }
                    }
                }
                catch
                {
                }
            }
            return entries;
        }

        private static void CopyRegistryValuesAsStrings(RegistryKey key, string prefix, Dictionary<string, string> dest)
        {
            string[] names = key.GetValueNames();
            for (int i = 0; i < names.Length; i++)
            {
                object val = key.GetValue(names[i], null);
                if (val == null)
                {
                    continue;
                }
                string text = val is string[] ? string.Join(" ", (string[])val) : Convert.ToString(val);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    dest[prefix + names[i]] = text;
                }
            }
        }

        private static void MatchWsdEnumEntries(
            string portName,
            string printerName,
            List<Dictionary<string, string>> entries,
            out string foundIp,
            out string foundUnc)
        {
            foundIp = null;
            foundUnc = null;
            string token = portName.StartsWith("WSD-", StringComparison.OrdinalIgnoreCase)
                ? portName.Substring(4)
                : portName;

            for (int pass = 1; pass <= 2; pass++)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    Dictionary<string, string> entry = entries[i];
                    bool hit = false;
                    foreach (KeyValuePair<string, string> kv in entry)
                    {
                        if (pass == 1 && !string.IsNullOrEmpty(token) && token.Length >= 8 &&
                            kv.Value.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            hit = true;
                            break;
                        }
                        if (pass == 2 && !string.IsNullOrEmpty(printerName) && printerName.Length >= 3 &&
                            (string.Equals(kv.Key, "FriendlyName", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(kv.Key, "DeviceDesc", StringComparison.OrdinalIgnoreCase)) &&
                            kv.Value.IndexOf(printerName, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            hit = true;
                            break;
                        }
                    }
                    if (!hit)
                    {
                        continue;
                    }

                    foundUnc = NetworkAddressHelper.ExtractUncFromWsdProperties(entry);
                    foundIp = NetworkAddressHelper.ExtractIpFromWsdProperties(entry);
                    if (!string.IsNullOrEmpty(foundUnc) || !string.IsNullOrEmpty(foundIp))
                    {
                        return;
                    }
                }
            }
        }

        private static string GetDefaultPrinterReadOnly()
        {
            try
            {
                int len = 0;
                WinSpoolNative.GetDefaultPrinter(null, ref len);
                if (len <= 0)
                {
                    len = 512;
                }
                StringBuilder sb = new StringBuilder(len + 4);
                int cap = sb.Capacity;
                if (WinSpoolNative.GetDefaultPrinter(sb, ref cap))
                {
                    string name = sb.ToString().Trim();
                    if (!string.IsNullOrEmpty(name))
                    {
                        return name;
                    }
                }
            }
            catch
            {
            }

            try
            {
                using (RegistryKey wk = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows", false))
                {
                    if (wk != null)
                    {
                        string dev = Convert.ToString(wk.GetValue("Device", string.Empty));
                        int comma = dev.IndexOf(',');
                        if (comma > 0)
                        {
                            return dev.Substring(0, comma).Trim();
                        }
                    }
                }
            }
            catch
            {
            }
            return string.Empty;
        }

        private static void PopulateOsVersionReadOnly(PrinterInventorySnapshot snapshot)
        {
            string caption = "Windows";
            int build = Environment.OSVersion.Version.Build;
            try
            {
                using (RegistryKey cv = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", false))
                {
                    if (cv != null)
                    {
                        string prod = Convert.ToString(cv.GetValue("ProductName", string.Empty)).Trim();
                        if (!string.IsNullOrEmpty(prod))
                        {
                            caption = prod;
                        }
                        string bStr = Convert.ToString(cv.GetValue("CurrentBuildNumber", cv.GetValue("CurrentBuild", string.Empty)));
                        int parsedBuild;
                        if (int.TryParse(bStr, out parsedBuild) && parsedBuild > 0)
                        {
                            build = parsedBuild;
                        }
                    }
                }
            }
            catch
            {
            }

            if (build >= 22000 && caption.IndexOf("Windows 10", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                caption = caption.Replace("Windows 10", "Windows 11");
            }
            snapshot.OsCaption = caption;
            snapshot.OsBuild = build;
            snapshot.IsWindows11 = build >= 22000 || caption.IndexOf("Windows 11", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static HashSet<string> GetAllLocalUsableIpv4Addresses()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic == null || nic.OperationalStatus != OperationalStatus.Up)
                    {
                        continue;
                    }
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                    {
                        continue;
                    }
                    IPInterfaceProperties props = nic.GetIPProperties();
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua != null && ua.Address != null && ua.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            string ip = ua.Address.ToString();
                            if (NetworkAddressHelper.IsUsableIPv4(ip))
                            {
                                set.Add(ip);
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            return set;
        }

        private static bool IsExcludedVirtualNicDescription(string desc)
        {
            if (string.IsNullOrWhiteSpace(desc))
            {
                return false;
            }
            string[] virtualTokens = new string[]
            {
                "vEthernet", "Hyper-V", "VMware", "VMnet", "VirtualBox", "WSL",
                "Docker", "Tailscale", "WireGuard", "ZeroTier", "Loopback", "Npcap", "TAP-Windows", "Bluetooth"
            };
            for (int i = 0; i < virtualTokens.Length; i++)
            {
                if (desc.IndexOf(virtualTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static string DetectPrimaryLocalIpv4()
        {
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                string fallbackIp = null;
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic == null || nic.OperationalStatus != OperationalStatus.Up)
                    {
                        continue;
                    }
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                    {
                        continue;
                    }

                    string desc = (nic.Name + " " + nic.Description);
                    if (IsExcludedVirtualNicDescription(desc))
                    {
                        continue;
                    }

                    IPInterfaceProperties props = nic.GetIPProperties();
                    bool hasGw = false;
                    foreach (GatewayIPAddressInformation gw in props.GatewayAddresses)
                    {
                        if (gw != null && gw.Address != null &&
                            gw.Address.AddressFamily == AddressFamily.InterNetwork &&
                            NetworkAddressHelper.IsUsableIPv4(gw.Address.ToString()))
                        {
                            hasGw = true;
                            break;
                        }
                    }

                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua != null && ua.Address != null && ua.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            string cand = ua.Address.ToString();
                            if (NetworkAddressHelper.IsUsableIPv4(cand))
                            {
                                if (hasGw)
                                {
                                    return cand;
                                }
                                if (fallbackIp == null)
                                {
                                    fallbackIp = cand;
                                }
                            }
                        }
                    }
                }
                if (!string.IsNullOrEmpty(fallbackIp))
                {
                    return fallbackIp;
                }
            }
            catch
            {
            }
            return "NO_IP";
        }

        // ====================================================================
        // [ISpoolerController] Production Spooler Service Control
        // ====================================================================
        public bool IsSpoolerRunning()
        {
            try
            {
                using (ServiceController sc = new ServiceController("Spooler"))
                {
                    return sc.Status == ServiceControllerStatus.Running;
                }
            }
            catch
            {
                return false;
            }
        }

        public bool StopSpooler(int timeoutMilliseconds)
        {
            try
            {
                using (ServiceController sc = new ServiceController("Spooler"))
                {
                    if (sc.Status == ServiceControllerStatus.Stopped)
                    {
                        return true;
                    }
                    if (sc.Status != ServiceControllerStatus.StopPending)
                    {
                        sc.Stop();
                    }
                    sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromMilliseconds(Math.Max(1000, timeoutMilliseconds)));
                    return sc.Status == ServiceControllerStatus.Stopped;
                }
            }
            catch
            {
                return false;
            }
        }

        public void StartSpooler(int timeoutMilliseconds)
        {
            try
            {
                using (ServiceController sc = new ServiceController("Spooler"))
                {
                    if (sc.Status == ServiceControllerStatus.Running)
                    {
                        return;
                    }
                    if (sc.Status == ServiceControllerStatus.StopPending)
                    {
                        sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromMilliseconds(Math.Max(1000, timeoutMilliseconds)));
                    }
                    if (sc.Status != ServiceControllerStatus.StartPending)
                    {
                        sc.Start();
                    }
                    sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromMilliseconds(Math.Max(1000, timeoutMilliseconds)));
                }
            }
            catch
            {
            }
        }

        // ====================================================================
        // [IProcessRunner] Controlled External Tool Invocation (pnputil / PrintUI)
        // ====================================================================
        public ProcessRunResult Run(string fileName, string arguments, int timeoutMilliseconds)
        {
            ProcessRunResult res = new ProcessRunResult();
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = fileName;
                psi.Arguments = arguments ?? string.Empty;
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        res.ExitCode = -1;
                        return res;
                    }
                    string stdout = proc.StandardOutput.ReadToEnd();
                    string stderr = proc.StandardError.ReadToEnd();
                    if (!proc.WaitForExit(Math.Max(1000, timeoutMilliseconds)))
                    {
                        try { proc.Kill(); } catch { }
                        res.ExitCode = 1460; // ERROR_TIMEOUT
                    }
                    else
                    {
                        res.ExitCode = proc.ExitCode;
                    }
                    res.StandardOutput = stdout ?? string.Empty;
                    res.StandardError = stderr ?? string.Empty;
                }
            }
            catch (Exception ex)
            {
                res.ExitCode = -1;
                res.StandardError = ex.Message;
            }
            return res;
        }

        public bool StartDetached(string fileName, string arguments)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = fileName;
                psi.Arguments = arguments ?? string.Empty;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = false;
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        // ====================================================================
        // [IPrinterRestoreGateway] Production Restore Mutations
        // ====================================================================
        public IReadOnlyList<string> GetInstalledDriverNames()
        {
            Dictionary<string, string> infMap;
            Dictionary<string, string> verMap;
            ReadInstalledDriversMetadataReadOnly(out infMap, out verMap);
            List<string> list = new List<string>();
            foreach (string key in infMap.Keys)
            {
                list.Add(key);
            }
            foreach (string key in verMap.Keys)
            {
                if (!infMap.ContainsKey(key))
                {
                    list.Add(key);
                }
            }
            return list;
        }

        public IReadOnlyList<string> GetAvailableUsbPorts()
        {
            HashSet<string> ports = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ReadKnownLocalPortsReadOnly(ports);
            List<string> usb = new List<string>();
            foreach (string p in ports)
            {
                string clean = p.TrimEnd(':');
                if (clean.StartsWith("USB", StringComparison.OrdinalIgnoreCase) && !usb.Contains(clean))
                {
                    usb.Add(clean);
                }
            }
            usb.Sort(StringComparer.OrdinalIgnoreCase);
            return usb;
        }

        public IReadOnlyList<string> GetAssignedPrinterPorts()
        {
            PrinterInventorySnapshot snap = CaptureSnapshot();
            List<string> used = new List<string>();
            for (int i = 0; i < snap.Printers.Count; i++)
            {
                string port = snap.Printers[i].PortName;
                if (!string.IsNullOrWhiteSpace(port))
                {
                    used.Add(port.Trim().TrimEnd(':'));
                }
            }
            return used;
        }

        public bool PortExists(string portName)
        {
            if (string.IsNullOrWhiteSpace(portName))
            {
                return false;
            }
            string target = portName.Trim().TrimEnd(':');
            HashSet<string> localPorts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ReadKnownLocalPortsReadOnly(localPorts);
            if (localPorts.Contains(target) || localPorts.Contains(target + ":"))
            {
                return true;
            }
            Dictionary<string, TcpPortMetadata> tcp = new Dictionary<string, TcpPortMetadata>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> hints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            ReadTcpPortsFromRegistryReadOnly(tcp, hints);
            return tcp.ContainsKey(target);
        }

        public bool EnsureTcpIpPort(StandardizedPortInfo portInfo, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (portInfo == null || string.IsNullOrWhiteSpace(portInfo.HostIp))
            {
                errorMessage = "TCP/IP 호스트 IP가 비어 있습니다.";
                return false;
            }

            string portName = string.IsNullOrWhiteSpace(portInfo.StandardizedPortName)
                ? portInfo.HostIp
                : portInfo.StandardizedPortName;

            if (PortExists(portName))
            {
                return true;
            }

            try
            {
                bool isLpr = string.Equals(portInfo.Protocol, "LPR", StringComparison.OrdinalIgnoreCase) &&
                             !string.IsNullOrWhiteSpace(portInfo.QueueName);
                int portNum = portInfo.PortNumber > 0 ? portInfo.PortNumber : (isLpr ? 515 : 9100);

                try
                {
                    if (!StopSpooler(8000))
                    {
                        throw new InvalidOperationException("인쇄 스풀러 중지를 확인하지 못해 TCP/IP 포트를 만들지 않았습니다.");
                    }
                    using (RegistryKey pk = Registry.LocalMachine.CreateSubKey(TcpMonitorPortsRegPath + "\\" + portName))
                    {
                        if (pk == null)
                        {
                            errorMessage = "TCP/IP 포트 레지스트리 키 생성 권한이 없습니다.";
                            return false;
                        }
                        pk.SetValue("Protocol", isLpr ? 2 : 1, RegistryValueKind.DWord);
                        pk.SetValue("Version", 2, RegistryValueKind.DWord);
                        pk.SetValue("HostName", portInfo.HostIp, RegistryValueKind.String);
                        pk.SetValue("IPAddress", string.Empty, RegistryValueKind.String);
                        pk.SetValue("HWAddress", string.Empty, RegistryValueKind.String);
                        pk.SetValue("PortNumber", portNum, RegistryValueKind.DWord);
                        pk.SetValue("SNMP Community", "public", RegistryValueKind.String);
                        pk.SetValue("SNMP Enabled", 0, RegistryValueKind.DWord);
                        pk.SetValue("SNMP Index", 1, RegistryValueKind.DWord);
                        if (isLpr)
                        {
                            pk.SetValue("Queue", portInfo.QueueName, RegistryValueKind.String);
                            pk.SetValue("Double Spool", 0, RegistryValueKind.DWord);
                            pk.SetValue("LPR Byte Counting", portInfo.LprByteCounting ? 1 : 0, RegistryValueKind.DWord);
                        }
                    }
                }
                finally
                {
                    StartSpooler(8000);
                }
                if (!IsSpoolerRunning())
                {
                    throw new InvalidOperationException("인쇄 스풀러가 다시 시작되지 않았습니다.");
                }
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        public bool EnsureSharedUncAccessAndPort(string uncPath, out string errorMessage)
        {
            errorMessage = string.Empty;
            string host;
            string share;
            if (!NetworkAddressHelper.TryParseUncShare(uncPath, out host, out share))
            {
                errorMessage = "유효한 공유 프린터 UNC 경로가 아닙니다: " + uncPath;
                return false;
            }

            TryAuthenticateRemoteHost(host);

            try
            {
                try
                {
                    if (!StopSpooler(8000))
                    {
                        throw new InvalidOperationException("인쇄 스풀러 중지를 확인하지 못해 공유 포트를 만들지 않았습니다.");
                    }
                    using (RegistryKey portsKey = Registry.LocalMachine.CreateSubKey(NtPortsRegPath))
                    {
                        if (portsKey != null)
                        {
                            portsKey.SetValue(uncPath, string.Empty, RegistryValueKind.String);
                        }
                    }
                }
                finally
                {
                    StartSpooler(8000);
                }
                if (!IsSpoolerRunning())
                {
                    throw new InvalidOperationException("인쇄 스풀러가 다시 시작되지 않았습니다.");
                }
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        private void TryAuthenticateRemoteHost(string host)
        {
            if (string.IsNullOrWhiteSpace(host) || _config.DefaultPasswords.Count == 0)
            {
                return;
            }
            string user = string.IsNullOrWhiteSpace(_config.DefaultUser) ? "admin" : _config.DefaultUser;
            string[] userFormats = new string[] { user, host + "\\" + user, ".\\" + user };
            string ipc = @"\\" + host + @"\IPC$";

            for (int p = 0; p < _config.DefaultPasswords.Count; p++)
            {
                string pw = _config.DefaultPasswords[p];
                for (int u = 0; u < userFormats.Length; u++)
                {
                    WinSpoolNative.NETRESOURCE nr = new WinSpoolNative.NETRESOURCE();
                    nr.dwType = 0;
                    nr.lpRemoteName = ipc;
                    int rc = WinSpoolNative.WNetAddConnection2W(nr, pw, userFormats[u], 0);
                    if (rc == 0)
                    {
                        PersistDomainCredential(host, userFormats[u], pw);
                        return;
                    }
                }
            }
        }

        private static void PersistDomainCredential(string host, string userName, string password)
        {
            byte[] pwBytes = Encoding.Unicode.GetBytes(password ?? string.Empty);
            IntPtr blob = IntPtr.Zero;
            try
            {
                if (pwBytes.Length > 0)
                {
                    blob = Marshal.AllocCoTaskMem(pwBytes.Length);
                    Marshal.Copy(pwBytes, 0, blob, pwBytes.Length);
                }
                WinSpoolNative.CREDENTIAL cred = new WinSpoolNative.CREDENTIAL();
                cred.Type = 2u; // CRED_TYPE_DOMAIN_PASSWORD
                cred.TargetName = host;
                cred.UserName = userName;
                cred.CredentialBlobSize = (uint)pwBytes.Length;
                cred.CredentialBlob = blob;
                cred.Persist = 2u; // CRED_PERSIST_LOCAL_MACHINE
                WinSpoolNative.CredWrite(ref cred, 0u);
            }
            finally
            {
                if (pwBytes.Length > 0)
                {
                    Array.Clear(pwBytes, 0, pwBytes.Length);
                }
                if (blob != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(blob);
                }
            }
        }

        public bool InstallDriverFromInf(string infPath, string driverName, out string installedDriverName, out string errorMessage)
        {
            installedDriverName = string.Empty;
            errorMessage = string.Empty;
            if (string.IsNullOrWhiteSpace(driverName))
            {
                errorMessage = "드라이버 이름이 비어 있습니다.";
                return false;
            }

            IReadOnlyList<string> existing = GetInstalledDriverNames();
            for (int i = 0; i < existing.Count; i++)
            {
                if (string.Equals(existing[i], driverName, StringComparison.OrdinalIgnoreCase))
                {
                    installedDriverName = existing[i];
                    return true;
                }
            }

            if (!string.IsNullOrWhiteSpace(infPath) && File.Exists(infPath))
            {
                Run("pnputil.exe", string.Format("/add-driver \"{0}\" /install", infPath), 45000);
                string args = string.Format("printui.dll,PrintUIEntry /ia /q /m \"{0}\" /f \"{1}\"", driverName, infPath);
                Run("rundll32.exe", args, 45000);
            }

            IReadOnlyList<string> after = GetInstalledDriverNames();
            for (int i = 0; i < after.Count; i++)
            {
                if (string.Equals(after[i], driverName, StringComparison.OrdinalIgnoreCase))
                {
                    installedDriverName = after[i];
                    return true;
                }
            }

            errorMessage = string.Format("드라이버 '{0}' 설치를 스풀러에서 확인하지 못했습니다.", driverName);
            return false;
        }

        public bool EnsurePrinterQueue(string printerName, string driverName, string portName, bool isSharedConnection, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (isSharedConnection && printerName.StartsWith(@"\\", StringComparison.Ordinal))
            {
                if (WinSpoolNative.AddPrinterConnection(printerName))
                {
                    return true;
                }
                int errConn = Marshal.GetLastWin32Error();
                errorMessage = "Win32 AddPrinterConnection 실패: " + errConn;
                return false;
            }

            PrinterInventorySnapshot snap = CaptureSnapshot();
            for (int i = 0; i < snap.Printers.Count; i++)
            {
                if (string.Equals(snap.Printers[i].Name, printerName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            WinSpoolNative.PRINTER_INFO_2 p2 = new WinSpoolNative.PRINTER_INFO_2();
            p2.pPrinterName = printerName;
            p2.pDriverName = driverName;
            p2.pPortName = portName;
            p2.pPrintProcessor = "winprint";
            p2.pDatatype = "RAW";
            p2.Attributes = WinSpoolConstants.PrinterAttributeLocal;

            IntPtr hPrt = WinSpoolNative.AddPrinter(null, 2u, ref p2);
            if (hPrt != IntPtr.Zero)
            {
                WinSpoolNative.ClosePrinter(hPrt);
                return true;
            }

            int err = Marshal.GetLastWin32Error();
            errorMessage = "Win32 AddPrinter 실패: " + err;
            return false;
        }

        public bool ApplyDevMode(string printerName, byte[] rawDevModeBytes, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (rawDevModeBytes == null || rawDevModeBytes.Length < 76)
            {
                return false;
            }

            IntPtr hPrinter = IntPtr.Zero;
            IntPtr pDm = IntPtr.Zero;
            IntPtr pInfo8 = IntPtr.Zero;
            try
            {
                WinSpoolNative.PRINTER_DEFAULTS pd = new WinSpoolNative.PRINTER_DEFAULTS();
                pd.DesiredAccess = WinSpoolNative.PrinterAllAccess;
                if (!WinSpoolNative.OpenPrinterWithDefaults(printerName, out hPrinter, ref pd) || hPrinter == IntPtr.Zero)
                {
                    errorMessage = "OpenPrinter 권한 획득 실패: " + Marshal.GetLastWin32Error();
                    return false;
                }

                pDm = Marshal.AllocHGlobal(rawDevModeBytes.Length);
                Marshal.Copy(rawDevModeBytes, 0, pDm, rawDevModeBytes.Length);

                WinSpoolNative.PRINTER_INFO_8 info8 = new WinSpoolNative.PRINTER_INFO_8();
                info8.pDevMode = pDm;
                pInfo8 = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WinSpoolNative.PRINTER_INFO_8)));
                Marshal.StructureToPtr(info8, pInfo8, false);

                if (!WinSpoolNative.SetPrinter(hPrinter, 8u, pInfo8, 0u))
                {
                    errorMessage = "SetPrinter(Level 8) 실패: " + Marshal.GetLastWin32Error();
                    return false;
                }
                return true;
            }
            finally
            {
                if (pInfo8 != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(pInfo8);
                }
                if (pDm != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(pDm);
                }
                if (hPrinter != IntPtr.Zero)
                {
                    WinSpoolNative.ClosePrinter(hPrinter);
                }
            }
        }

        public bool SetDefaultPrinter(string printerName)
        {
            if (string.IsNullOrWhiteSpace(printerName))
            {
                return false;
            }
            try
            {
                using (RegistryKey wk = Registry.CurrentUser.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows"))
                {
                    if (wk != null)
                    {
                        wk.SetValue("LegacyDefaultPrinterMode", 1, RegistryValueKind.DWord);
                    }
                }
            }
            catch
            {
            }
            return WinSpoolNative.SetDefaultPrinter(printerName);
        }

        public object ReadPrinterAttributesRegValue(string printerName)
        {
            if (string.IsNullOrWhiteSpace(printerName))
            {
                return null;
            }
            using (RegistryKey pk = Registry.LocalMachine.OpenSubKey(SystemPrintersRegPath + "\\" + printerName, false))
            {
                if (pk == null)
                {
                    return null;
                }
                return pk.GetValue("Attributes", null);
            }
        }

        public void WritePrinterAttributesRegDword(string printerName, int regDwordValue)
        {
            if (string.IsNullOrWhiteSpace(printerName))
            {
                return;
            }
            using (RegistryKey pk = Registry.LocalMachine.OpenSubKey(SystemPrintersRegPath + "\\" + printerName, true))
            {
                if (pk != null)
                {
                    pk.SetValue("Attributes", regDwordValue, RegistryValueKind.DWord);
                }
            }
        }

        public void DisableTcpPortSnmpInRegistry(string portName)
        {
            if (string.IsNullOrWhiteSpace(portName))
            {
                return;
            }
            using (RegistryKey pk = Registry.LocalMachine.OpenSubKey(TcpMonitorPortsRegPath + "\\" + portName, true))
            {
                if (pk != null)
                {
                    pk.SetValue("SNMP Enabled", 0, RegistryValueKind.DWord);
                }
            }
        }
    }
}
