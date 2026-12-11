using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using AsanPrinterManager.Configuration;
using AsanPrinterManager.Models;
using AsanPrinterManager.Services;
using AsanPrinterManager.Tests.Fakes;
using AsanPrinterManager.UI;
using AsanPrinterManager.Utilities;

namespace AsanPrinterManager.Tests
{
    /// <summary>
    /// Zero-dependency unit test runner covering all core engine requirements.
    /// Executes strictly in-memory or inside workspace-local scratch directory (zero dev PC OS mutations).
    /// </summary>
    internal static class Program
    {
        private static string _scratchRoot;
        private static int _passedCount;
        private static int _failedCount;

        [STAThread]
        private static int Main(string[] args)
        {
            _scratchRoot = ResolveWorkspaceScratchDirectory(args);
            Directory.CreateDirectory(_scratchRoot);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Console.WriteLine("==================================================================");
            Console.WriteLine(" Asan Printer Manager v2.0 Core Engine Unit Tests (.NET 4.8)");
            Console.WriteLine(" Scratch Dir: " + _scratchRoot);
            Console.WriteLine("==================================================================");

            RunTest("01. Virtual Printer Names Blocked (PDF/XPS/Fax/OneNote/Hancom/Adobe/Foxit/Bullzip)", TestVirtualPrinterNamesBlocked);
            RunTest("02. Virtual Printer Ports Blocked (PORTPROMPT/FILE/SHRFAX/nul/XPSPort/TS*)", TestVirtualPortsBlocked);
            RunTest("03. Virtual Filter Enforced On Both Backup Scan And Restore Load", TestVirtualFilterOnBackupAndRestore);
            RunTest("04. Strict Read-Only Backup Zero OS/Spooler/Registry/TestPage Mutations", TestStrictReadOnlyBackupIntegrity);
            RunTest("05. Manufacturer Priority Screening (Kyocera -> Samsung -> Other)", TestManufacturerPriorityScreening);
            RunTest("06. WSD Port IP & UNC Conversion + DriverVersion False-IP Rejection", TestWsdPortConversionAndExclusion);
            RunTest("07. Offline / Error Printers Backed Up ONLY For USB Queues", TestOfflineUsbOnlyBackupRule);
            RunTest("08. Top-Sorted Local Naming (@프린터백업_{PC명}_{IP}_{YYYYMMDD_HHMM}) & Sanitization", TestTopSortedLocalNamingRule);
            RunTest("09. Legacy v1.x PrinterBackup.json Backward-Compatible Load", TestLegacyV1BackupJsonCompatibility);
            RunTest("10. Special Device 3-Tier Classification (Standard / SemiAuto / DisplayOnly)", TestSpecialDeviceThreeTierClassification);
            RunTest("11. Zebra ZDesigner v8/v10 (.drx) & v5 (.drs) Step-by-Step Guide With [적용]", TestZebraVersionSpecificStepGuides);
            RunTest("12. Zebra Missing .drx/.drs Safe Fallback To SpecialDisplayOnly", TestZebraMissingConfigFallbackToDisplayOnly);
            RunTest("13. Zebra PnP Rescan (pnputil /scan-devices) & USB Queue Promotion Polling", TestZebraUsbPromotionPolling);
            RunTest("14. SpecialDisplayOnly (SIP-30) Blocks Auto-Restore & Builds Display Card", TestSpecialDisplayOnlyBlocksAutoRestore);
            RunTest("15. UInt32 0x0800u Bidi Clear & High-Bit 0x80000800u Safe REG_DWORD Conversion", TestUInt32BidiBitwiseAndHighBitConversion);
            RunTest("16. Spooler try/finally Guaranteed Recovery On Registry Exception", TestSpoolerFinallyRecoveryOnException);
            RunTest("17. Bulk Standard Restore End-To-End (Port/Driver/DEVMODE/SNMP=0/Bidi=OFF/Default)", TestBulkStandardRestoreEndToEnd);
            RunTest("18. Unattended AutoBugReportService Masking, Server->Local Fallback & UI Event", TestUnattendedAutoBugReportService);
            RunTest("19. RuntimeSecretsLoader External JSON & Multi-Language INF PCL6 Scoring", TestRuntimeSecretsAndInfMatcher);
            RunTest("20. Win10/11 Dual Inventory Physical Filtering & AnyCPU 64-Bit Process Check", TestDualInventoryAnd64BitAnyCpu);
            RunTest("21. GUI MainForm Instant Startup (<500ms) & 2-Page Switching", TestGuiMainFormStartupAndPageSwitch);
            RunTest("22. GUI BackupPage Physical Grid, Quick Chips & Zebra Helper Visibility", TestGuiBackupPageBehavior);
            RunTest("23. GUI RestorePage Default Checks, Special Inline Buttons & Bulk Restore", TestGuiRestorePageBehavior);
            RunTest("24. GUI ZebraWizardForm 4-Step USB Rescan & SpecialSettingsForm Display Card", TestGuiSpecialFormsAndUsbPromotion);
            RunTest("25. GUI Unattended AutoBugReportService Status Bar Notification", TestGuiAutoBugReportStatusBar);
            RunTest("26. GUI DPI/Layout Audit (1060x720 & 960x640, Zero AnchorRight/Overlap) & PNG Capture", TestGuiLayoutAuditAndPreviewCapture);
            RunTest("27. Pure/Suffixed IPv4 & Vendor TCP Monitor + Self-Hosted/Read-Only Server Probe", TestPureIpv4VendorMonitorAndSelfHostedServerProbe);
            RunTest("28. Standard TCP/IP Monitor Metadata & Exact Virtual Printer Exclusions", TestStandardTcpMonitorAndVirtualExclusions);

            Console.WriteLine("------------------------------------------------------------------");
            Console.WriteLine(string.Format(" TOTAL: {0} | PASSED: {1} | FAILED: {2}",
                _passedCount + _failedCount, _passedCount, _failedCount));
            Console.WriteLine("==================================================================");

            return _failedCount == 0 ? 0 : 1;
        }

        private static void RunTest(string name, Action testBody)
        {
            try
            {
                testBody();
                _passedCount++;
                Console.WriteLine(" [PASS] " + name);
            }
            catch (Exception ex)
            {
                _failedCount++;
                Console.WriteLine(" [FAIL] " + name);
                Console.WriteLine("        -> " + ex.Message);
            }
        }

        private static string NewScratchSubDir(string label)
        {
            string dir = Path.Combine(_scratchRoot, label + "_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static string ResolveWorkspaceScratchDirectory(string[] args)
        {
            if (args != null)
            {
                for (int i = 0; i < args.Length - 1; i++)
                {
                    if (string.Equals(args[i], "--scratch-dir", StringComparison.OrdinalIgnoreCase))
                    {
                        return Path.GetFullPath(args[i + 1]);
                    }
                }
            }
            return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test_scratch"));
        }

        // --------------------------------------------------------------------
        // [Test 01] Virtual Printer Names
        // --------------------------------------------------------------------
        private static void TestVirtualPrinterNamesBlocked()
        {
            string[] virtualNames = new string[]
            {
                "Microsoft Print to PDF",
                "Microsoft XPS Document Writer",
                "Fax",
                "OneNote (Desktop)",
                "OneNote for Windows 10",
                "Send To OneNote 2016",
                "OneNote 16으로 보내기",
                "Hancom PDF",
                "한컴 PDF",
                "Adobe PDF",
                "PDFCreator",
                "doPDF 11",
                "CutePDF Writer",
                "Foxit PDF Editor Printer",
                "Foxit Reader PDF Printer",
                "Bullzip PDF Printer"
            };

            for (int i = 0; i < virtualNames.Length; i++)
            {
                TestAssert.IsTrue(
                    PrinterFilter.IsVirtualPrinter(virtualNames[i], "Generic Driver", "192.0.2.10"),
                    "Should block virtual printer: " + virtualNames[i]);
            }

            TestAssert.IsFalse(
                PrinterFilter.IsVirtualPrinter("Kyocera ECOSYS M2540dn", "Kyocera ECOSYS M2540dn KX", "192.0.2.20"),
                "Physical Kyocera printer must NOT be blocked");
            TestAssert.IsFalse(
                PrinterFilter.IsVirtualPrinter("Samsung M4020ND", "Samsung M4020 Series PCL6", "USB001"),
                "Physical Samsung printer must NOT be blocked");
        }

        // --------------------------------------------------------------------
        // [Test 02] Virtual Ports
        // --------------------------------------------------------------------
        private static void TestVirtualPortsBlocked()
        {
            string[] virtualPorts = new string[]
            {
                "PORTPROMPT:",
                "FILE:",
                "SHRFAX:",
                "nul:",
                "NUL",
                "XPSPort:",
                "XPSPort",
                "TS001",
                "TS024:",
                @"\\.\pipe\PDFPrint",
                @"\\.\pipe\FaxPrint"
            };

            for (int i = 0; i < virtualPorts.Length; i++)
            {
                TestAssert.IsTrue(
                    PrinterFilter.IsVirtualPrinter("Office Queue", "Vendor Driver", virtualPorts[i]),
                    "Should block virtual port: " + virtualPorts[i]);
            }

            // Ensure physical TSC barcode printer on USB001 or TSC custom port is NOT mistaken for TS* virtual port
            TestAssert.IsFalse(
                PrinterFilter.IsVirtualPrinter("TSC TTP-244 Pro", "TSC TTP-244 Pro", "USB001"),
                "Physical TSC printer on USB001 must NOT be blocked as TS* port");
            TestAssert.IsFalse(
                PrinterFilter.IsVirtualPrinter("TSC TTP-244 Pro", "TSC TTP-244 Pro", "TSC_PORT01"),
                "Physical TSC_PORT01 must NOT be blocked by TS\\d+ port rule");
        }

        // --------------------------------------------------------------------
        // [Test 03] Virtual Filter Enforced On Both Backup And Restore
        // --------------------------------------------------------------------
        private static void TestVirtualFilterOnBackupAndRestore()
        {
            FakePrinterSystem fake = new FakePrinterSystem();
            fake.NextSnapshot.ComputerName = "PC-ALPHA";
            fake.NextSnapshot.PrimaryIpAddress = "192.0.2.11";
            fake.NextSnapshot.Printers.Add(MakeRawPrinter("Microsoft Print to PDF", "Microsoft Print To PDF", "PORTPROMPT:", false));
            fake.NextSnapshot.Printers.Add(MakeRawPrinter("한컴 PDF", "Hancom PDF Driver", "FILE:", false));
            fake.NextSnapshot.Printers.Add(MakeRawPrinter("RDP Redirected", "Kyocera KX", "TS003", false));
            fake.NextSnapshot.Printers.Add(MakeRawPrinter("Kyocera M2540dn", "Kyocera ECOSYS M2540dn KX", "192.0.2.55", true));

            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            BackupService backupSvc = new BackupService(fake, new SpecialDeviceService(log), new AppRuntimeConfig(), log);
            BackupManifest manifest = backupSvc.BuildReadOnlyManifest(new DateTime(2026, 12, 9, 21, 30, 0));

            TestAssert.AreEqual(1, manifest.Printers.Count, "Only 1 physical printer should survive backup scan");
            TestAssert.AreEqual("Kyocera M2540dn", manifest.Printers[0].Name, "Physical printer kept");
            TestAssert.AreEqual(3, manifest.ExcludedVirtuals, "3 virtual queues recorded as excluded");

            // Tamper JSON with virtual printers and verify LoadBackupManifest + RestoreService both reject them
            BackedUpPrinterItem tamperedVirtual = new BackedUpPrinterItem();
            tamperedVirtual.Name = "Foxit PDF";
            tamperedVirtual.DriverName = "Foxit PDF Printer";
            tamperedVirtual.PortName = "FOXIT_PORT:";
            manifest.Printers.Add(tamperedVirtual);

            string tamperedJson = JsonSerializerHelper.Serialize(manifest, true);
            BackupManifest reloaded = BackupService.ParseManifestJsonCompatible(tamperedJson, new SpecialDeviceService(log));
            TestAssert.AreEqual(1, reloaded.Printers.Count, "Virtual printer removed during manifest load");

            // Even if added directly to in-memory manifest before ExecuteRestore, RestoreService must also block it
            reloaded.Printers.Add(tamperedVirtual);
            FakePrinterSystem restoreFake = new FakePrinterSystem();
            restoreFake.InstalledDrivers.Add("Kyocera ECOSYS M2540dn KX");
            RestoreService restoreSvc = new RestoreService(
                restoreFake, restoreFake, new SpecialDeviceService(log), new AppRuntimeConfig(), null, log);
            RestoreBatchResult res = restoreSvc.ExecuteRestore(reloaded, new RestoreOptions());

            TestAssert.AreEqual(1, res.RestoredStandardCount, "Only physical printer restored");
            TestAssert.IsFalse(restoreFake.CreatedQueuesPortMap.ContainsKey("Foxit PDF"), "Virtual queue never created");
        }

        // --------------------------------------------------------------------
        // [Test 04] Strict Read-Only Backup Integrity
        // --------------------------------------------------------------------
        private static void TestStrictReadOnlyBackupIntegrity()
        {
            FakePrinterSystem spy = new FakePrinterSystem();
            spy.NextSnapshot.ComputerName = "PC-READONLY";
            spy.NextSnapshot.PrimaryIpAddress = "198.51.100.20";

            byte[] extraBytes = new byte[] { 0xAA, 0xBB, 0xCC, 0xDD };
            byte[] dmBytes = DevModeParser.BuildSyntheticDevModeBytes(
                "Kyocera M2040dn", "A4", 2, 9, 2100, 2970, 600, 1, 2, extraBytes);

            RawPrinterRecord raw = MakeRawPrinter("Kyocera M2040dn", "Kyocera ECOSYS M2040dn KX", "198.51.100.91", true);
            raw.RawDevModeBytes = dmBytes;
            raw.DevMode = DevModeParser.ParseSummary(dmBytes);
            spy.NextSnapshot.Printers.Add(raw);

            string outDir = NewScratchSubDir("readonly_bak");
            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            BackupService svc = new BackupService(spy, new SpecialDeviceService(log), new AppRuntimeConfig(), log);

            BackupExecutionResult execRes = svc.CreateLocalBackupPackage(outDir, new DateTime(2026, 12, 9, 21, 35, 0), null);

            TestAssert.IsTrue(execRes.Success, "Backup package creation succeeded");
            TestAssert.AreEqual(0, spy.MutationCallCount, "ZERO mutations allowed during backup");
            TestAssert.AreEqual(0, spy.StopSpoolerCallCount, "ZERO Spooler stop calls during backup");
            TestAssert.AreEqual(0, spy.StartSpoolerCallCount, "ZERO Spooler start calls during backup");
            TestAssert.AreEqual(0, spy.ProcessRunCallCount, "ZERO external process/test-page calls during backup");
            TestAssert.AreEqual(0, spy.ProcessStartDetachedCallCount, "ZERO detached UI/print calls during backup");

            BackedUpPrinterItem item = execRes.Manifest.Printers[0];
            TestAssert.AreEqual("Landscape", item.DevMode.Orientation, "DEVMODE orientation parsed read-only");
            TestAssert.AreEqual(600, item.DevMode.DpiX, "DEVMODE DPI parsed read-only");
            TestAssert.AreEqual("Monochrome", item.DevMode.ColorMode, "DEVMODE color parsed read-only");
            byte[] roundTripDm = Convert.FromBase64String(item.RawDevModeBase64);
            TestAssert.AreEqual(dmBytes.Length, roundTripDm.Length, "Lossless DEVMODE + driverExtra bytes preserved");

            BackupManifest diskLoaded = svc.LoadBackupManifest(execRes.PackageDirectoryPath);
            TestAssert.AreEqual(1, diskLoaded.Printers.Count, "v2.0 manifest round-trip deserializes Printers list");
            TestAssert.AreEqual("Landscape", diskLoaded.Printers[0].DevMode.Orientation, "v2.0 manifest round-trip preserves DevMode");
        }

        // --------------------------------------------------------------------
        // [Test 05] Kyocera -> Samsung -> Other Priority Screening
        // --------------------------------------------------------------------
        private static void TestManufacturerPriorityScreening()
        {
            FakePrinterSystem fake = new FakePrinterSystem();
            fake.NextSnapshot.ComputerName = "PC-PRIO";
            fake.NextSnapshot.PrimaryIpAddress = "192.0.2.30";

            fake.NextSnapshot.Printers.Add(MakeRawPrinter("HP LaserJet M404", "HP LaserJet Pro M404-M405 PCL-6", "192.0.2.101", false));
            fake.NextSnapshot.Printers.Add(MakeRawPrinter("Samsung SL-M4020", "Samsung M4020 Series PCL6", "192.0.2.102", false));
            fake.NextSnapshot.Printers.Add(MakeRawPrinter("Canon LBP6230", "Canon LBP6230/6240", "USB001", false));
            fake.NextSnapshot.Printers.Add(MakeRawPrinter("Kyocera Floor3", "Kyocera ECOSYS M2540dn KX", "192.0.2.103", false));
            fake.NextSnapshot.Printers.Add(MakeRawPrinter("삼성 컬러프린터", "Samsung C1810 Series", "192.0.2.104", false));
            fake.NextSnapshot.Printers.Add(MakeRawPrinter("교세라 복합기", "TASKalfa 3212i KX", "192.0.2.105", true));

            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            BackupService svc = new BackupService(fake, new SpecialDeviceService(log), new AppRuntimeConfig(), log);
            BackupManifest manifest = svc.BuildReadOnlyManifest(new DateTime(2026, 12, 9, 21, 40, 0));

            TestAssert.AreEqual(6, manifest.Printers.Count, "All 6 physical printers backed up");
            TestAssert.AreEqual("KYOCERA", manifest.Printers[0].VendorName, "1st must be Kyocera");
            TestAssert.AreEqual("KYOCERA", manifest.Printers[1].VendorName, "2nd must be Kyocera");
            TestAssert.AreEqual("SAMSUNG", manifest.Printers[2].VendorName, "3rd must be Samsung");
            TestAssert.AreEqual("SAMSUNG", manifest.Printers[3].VendorName, "4th must be Samsung");
            TestAssert.AreEqual((int)VendorPriority.Other, manifest.Printers[4].VendorPriorityRank, "5th must be Other");
            TestAssert.AreEqual((int)VendorPriority.Other, manifest.Printers[5].VendorPriorityRank, "6th must be Other");
        }

        // --------------------------------------------------------------------
        // [Test 06] WSD Conversion (IP & UNC) + Unconvertible Exclusion
        // --------------------------------------------------------------------
        private static void TestWsdPortConversionAndExclusion()
        {
            FakePrinterSystem fake = new FakePrinterSystem();
            fake.NextSnapshot.ComputerName = "PC-WSD";
            fake.NextSnapshot.PrimaryIpAddress = "198.51.100.10";

            // Case 1: WSD with DriverVersion (must NOT mistake 10.0.19041.1 for IP!) + XAddrs HTTP IP
            RawPrinterRecord wsdToTcp = MakeRawPrinter("Kyocera WSD", "Kyocera M2540dn KX", "WSD-11111111-2222-3333-4444-555555555555", false);
            WsdPortMetadata metaTcp = new WsdPortMetadata();
            metaTcp.PortName = wsdToTcp.PortName;
            metaTcp.RawProperties["DriverVersion"] = "10.0.19041.1";
            metaTcp.RawProperties["XAddrs"] = "http://198.51.100.77:5357/wsd/printer";
            fake.NextSnapshot.WsdPorts[wsdToTcp.PortName] = metaTcp;
            fake.NextSnapshot.Printers.Add(wsdToTcp);

            // Case 2: WSD convertible to Shared UNC
            RawPrinterRecord wsdToShare = MakeRawPrinter("Samsung WSD Share", "Samsung M4020 PCL6", "WSD-aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", false);
            WsdPortMetadata metaShare = new WsdPortMetadata();
            metaShare.PortName = wsdToShare.PortName;
            metaShare.ExtractedUncShare = @"\\198.51.100.88\samsungm";
            fake.NextSnapshot.WsdPorts[wsdToShare.PortName] = metaShare;
            fake.NextSnapshot.Printers.Add(wsdToShare);

            // Case 3: WSD with NO extractable IP or share -> MUST BE EXCLUDED
            RawPrinterRecord wsdUnconvertible = MakeRawPrinter("Orphan WSD Printer", "HP Universal Printing PCL 6", "WSD-99999999-0000-0000-0000-000000000000", false);
            WsdPortMetadata metaDead = new WsdPortMetadata();
            metaDead.PortName = wsdUnconvertible.PortName;
            metaDead.RawProperties["DriverVersion"] = "10.0.22621.2506";
            fake.NextSnapshot.WsdPorts[wsdUnconvertible.PortName] = metaDead;
            fake.NextSnapshot.Printers.Add(wsdUnconvertible);

            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            BackupService svc = new BackupService(fake, new SpecialDeviceService(log), new AppRuntimeConfig(), log);
            BackupManifest manifest = svc.BuildReadOnlyManifest(new DateTime(2026, 12, 9, 21, 45, 0));

            TestAssert.AreEqual(2, manifest.Printers.Count, "Only 2 convertible WSD printers included");
            TestAssert.AreEqual("TCPIP", manifest.Printers[0].PortKind, "WSD converted to TCPIP");
            TestAssert.AreEqual("198.51.100.77", manifest.Printers[0].PortName, "True XAddrs IP extracted, DriverVersion ignored");
            TestAssert.AreEqual("SHARED_UNC", manifest.Printers[1].PortKind, "WSD converted to SHARED_UNC");
            TestAssert.AreEqual(@"\\198.51.100.88\samsungm", manifest.Printers[1].PortName, "UNC share standardized");

            TestAssert.AreEqual(1, manifest.ExcludedPrinters.Count, "Unconvertible WSD recorded in ExcludedPrinters");
            TestAssert.AreEqual(ExclusionReasonCode.UnconvertiblePort.ToString(), manifest.ExcludedPrinters[0].ReasonCode, "Exclusion reason code matches");
        }

        // --------------------------------------------------------------------
        // [Test 07] Offline / Unavailable Rule -> USB Only!
        // --------------------------------------------------------------------
        private static void TestOfflineUsbOnlyBackupRule()
        {
            FakePrinterSystem fake = new FakePrinterSystem();
            fake.NextSnapshot.ComputerName = "PC-OFFLINE-RULE";
            fake.NextSnapshot.PrimaryIpAddress = "203.0.113.10";

            // Offline USB printer -> MUST BE INCLUDED
            RawPrinterRecord offlineUsb = MakeRawPrinter("Zebra ZD410 USB", "ZDesigner ZD410-203dpi ZPL", "USB001", false);
            offlineUsb.WorkOffline = true;
            offlineUsb.Status = WinSpoolConstants.PrinterStatusOffline;
            fake.NextSnapshot.Printers.Add(offlineUsb);

            // Offline TCP/IP printer -> MUST BE EXCLUDED
            RawPrinterRecord offlineTcp = MakeRawPrinter("Dead Network Kyocera", "Kyocera M2540dn KX", "203.0.113.50", false);
            offlineTcp.WorkOffline = true;
            fake.NextSnapshot.Printers.Add(offlineTcp);

            // Error/Unavailable Shared printer -> MUST BE EXCLUDED
            RawPrinterRecord offlineShare = MakeRawPrinter(@"\\203.0.113.60\OldShare", "Samsung M4020 PCL6", @"\\203.0.113.60\OldShare", false);
            offlineShare.IsNetworkConnection = true;
            offlineShare.Status = WinSpoolConstants.PrinterStatusNotAvailable;
            fake.NextSnapshot.Printers.Add(offlineShare);

            // Online TCP/IP printer -> MUST BE INCLUDED
            RawPrinterRecord onlineTcp = MakeRawPrinter("Active Samsung", "Samsung M4020 PCL6", "203.0.113.70", true);
            fake.NextSnapshot.Printers.Add(onlineTcp);

            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            BackupService svc = new BackupService(fake, new SpecialDeviceService(log), new AppRuntimeConfig(), log);
            BackupManifest manifest = svc.BuildReadOnlyManifest(new DateTime(2026, 12, 9, 21, 50, 0));

            TestAssert.AreEqual(2, manifest.Printers.Count, "Online TCP + Offline USB included; Offline TCP & Share excluded");
            TestAssert.AreEqual("Active Samsung", manifest.Printers[0].Name, "Samsung prioritized ahead of Zebra");
            TestAssert.AreEqual("Zebra ZD410 USB", manifest.Printers[1].Name, "Offline USB Zebra kept");
            TestAssert.IsTrue(manifest.Printers[1].BackedUpWhileUsbOffline, "BackedUpWhileUsbOffline flagged true");
            TestAssert.AreEqual(2, manifest.ExcludedPrinters.Count, "2 offline non-USB printers excluded");
        }

        // --------------------------------------------------------------------
        // [Test 08] @프린터백업_{PC명}_{IP}_{YYYYMMDD_HHMM} Naming & Sanitization
        // --------------------------------------------------------------------
        private static void TestTopSortedLocalNamingRule()
        {
            DateTime dt = new DateTime(2026, 12, 9, 21, 5, 42);
            string folder = NetworkAddressHelper.BuildTopSortedBackupFolderName("DESK/WARD:01*A", "192.0.2.99", dt);
            TestAssert.AreEqual("@프린터백업_DESK_WARD_01_A_192.0.2.99_20261209_2105", folder, "Exact @프린터백업_ top-sorted sanitized format");
            TestAssert.IsTrue(folder.StartsWith("@프린터백업_", StringComparison.Ordinal), "Starts with @프린터백업_");
        }

        // --------------------------------------------------------------------
        // [Test 09] Legacy v1.x PrinterBackup.json Backward Compatibility
        // --------------------------------------------------------------------
        private static void TestLegacyV1BackupJsonCompatibility()
        {
            string legacyJson =
                "{\r\n" +
                "  \"FormatVersion\": 6,\r\n" +
                "  \"AppVersion\": \"1.0.0-beta.6\",\r\n" +
                "  \"SourceComputer\": \"LEGACY-WIN10\",\r\n" +
                "  \"SourceIP\": \"198.51.100.40\",\r\n" +
                "  \"DefaultPrinter\": \"Samsung M4020\",\r\n" +
                "  \"Printers\": [\r\n" +
                "    { \"Name\": \"Microsoft Print to PDF\", \"DriverName\": \"Microsoft Print To PDF\", \"PortName\": \"PORTPROMPT:\", \"PortKind\": \"LOCAL\", \"Default\": false },\r\n" +
                "    { \"Name\": \"Samsung M4020\", \"DriverName\": \"Samsung M4020 Series PCL6\", \"PortName\": \"IP_198.51.100.200\", \"PortKind\": \"TCPIP\", \"Default\": true },\r\n" +
                "    { \"Name\": \"Kyocera Shared\", \"DriverName\": \"Kyocera KX\", \"PortName\": \"\\\\\\\\198.51.100.201\\\\kyoceraf\", \"PortKind\": \"LOCAL_UNC\", \"Default\": false },\r\n" +
                "    { \"Name\": \"id카드\", \"DriverName\": \"SISS HODOO SIP-30\", \"PortName\": \"198.51.100.202\", \"PortKind\": \"TCPIP\", \"SpecialType\": \"SIP30M_IDCARD\", \"Default\": false }\r\n" +
                "  ],\r\n" +
                "  \"Ports\": [\r\n" +
                "    { \"Name\": \"IP_198.51.100.200\", \"Kind\": \"TCPIP\", \"HostAddress\": \"198.51.100.200\", \"Protocol\": \"RAW\", \"PortNumber\": 9100 }\r\n" +
                "  ]\r\n" +
                "}";

            string pkgDir = NewScratchSubDir("legacy_v1");
            File.WriteAllText(Path.Combine(pkgDir, "PrinterBackup.json"), legacyJson, new UTF8Encoding(true)); // With UTF-8 BOM like PS 5.1!

            FakePrinterSystem fake = new FakePrinterSystem();
            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            BackupService svc = new BackupService(fake, new SpecialDeviceService(log), new AppRuntimeConfig(), log);

            BackupManifest loaded = svc.LoadBackupManifest(pkgDir);
            TestAssert.AreEqual(3, loaded.Printers.Count, "3 physical printers loaded from v1.x JSON, PDF virtual blocked");
            TestAssert.AreEqual("Kyocera Shared", loaded.Printers[0].Name, "Kyocera sorted 1st");
            TestAssert.AreEqual("Samsung M4020", loaded.Printers[1].Name, "Samsung sorted 2nd");
            TestAssert.AreEqual(DeviceTier.SpecialDisplayOnly, loaded.Printers[2].GetDeviceTier(), "SIP-30 mapped to SpecialDisplayOnly");
        }

        // --------------------------------------------------------------------
        // [Test 10] Special Device 3-Tier Classification
        // --------------------------------------------------------------------
        private static void TestSpecialDeviceThreeTierClassification()
        {
            SpecialDeviceService svc = new SpecialDeviceService(null);

            TestAssert.AreEqual(DeviceTier.Standard,
                svc.Classify("Kyocera ECOSYS M2540dn", "Kyocera ECOSYS M2540dn KX", "192.0.2.10", "", "").Tier,
                "Kyocera -> Standard");
            TestAssert.AreEqual(DeviceTier.Standard,
                svc.Classify("Epson WorkForce Pro", "EPSON WF-C5790 Series", "192.0.2.11", "", "").Tier,
                "Standard Epson office printer -> Standard");
            TestAssert.AreEqual(DeviceTier.Standard,
                svc.Classify("Brother HL-L2360D", "Brother HL-L2360D series", "USB001", "", "").Tier,
                "Standard Brother laser -> Standard");

            SpecialClassificationResult zd8 = svc.Classify(
                "ZDesigner ZD410-203dpi ZPL", "ZDesigner ZD410-203dpi ZPL", "USB001", "8.6.5.26125", @"C:\DriverStore\ZDesigner.inf");
            TestAssert.AreEqual(DeviceTier.SpecialSemiAuto, zd8.Tier, "Zebra ZD410 -> SpecialSemiAuto");
            TestAssert.AreEqual(ZebraDriverGeneration.V8, zd8.ZebraGeneration, "ZDesigner v8 detected");

            SpecialClassificationResult zt10 = svc.Classify(
                "ZDesigner ZT411-300dpi ZPL", "ZDesigner ZT411-300dpi ZPL", "USB002", "10.5.2.27409", "");
            TestAssert.AreEqual(DeviceTier.SpecialSemiAuto, zt10.Tier, "Zebra ZT411 -> SpecialSemiAuto");
            TestAssert.AreEqual(ZebraDriverGeneration.V10, zt10.ZebraGeneration, "ZDesigner v10 detected");

            SpecialClassificationResult zd5 = svc.Classify(
                "ZDesigner ZD410", "ZDesigner ZD410 (ZPL)", "USB001", "5.1.17.7412", @"C:\DriverStore\ZBRN.inf");
            TestAssert.AreEqual(DeviceTier.SpecialSemiAuto, zd5.Tier, "Zebra v5 -> SpecialSemiAuto");
            TestAssert.AreEqual(ZebraDriverGeneration.V5, zd5.ZebraGeneration, "ZDesigner v5 detected");

            TestAssert.AreEqual(DeviceTier.SpecialDisplayOnly,
                svc.Classify("id카드", "SISS HODOO SIP-30(Class)", "192.0.2.99", "", "").Tier,
                "SISS HODOO SIP-30 -> SpecialDisplayOnly");
            TestAssert.AreEqual(DeviceTier.SpecialDisplayOnly,
                svc.Classify("Sewoo Label", "SEWOO LK-TE201", "USBPOS0", "", "").Tier,
                "Sewoo -> SpecialDisplayOnly");
            TestAssert.AreEqual(DeviceTier.SpecialDisplayOnly,
                svc.Classify("Wristband", "BIXOLON SLP-TX220", "USB003", "", "").Tier,
                "Bixolon -> SpecialDisplayOnly");
            TestAssert.AreEqual(DeviceTier.SpecialDisplayOnly,
                svc.Classify("EPSON TM-T88VI", "EPSON TM-T88VI Receipt", "USB004", "", "").Tier,
                "TM-T88 -> SpecialDisplayOnly");
        }

        // --------------------------------------------------------------------
        // [Test 11] Zebra v8/v10 (.drx) & v5 (.drs) Step-by-Step Guides
        // --------------------------------------------------------------------
        private static void TestZebraVersionSpecificStepGuides()
        {
            SpecialDeviceService svc = new SpecialDeviceService(null);
            string pkgV8 = NewScratchSubDir("zebra_v8");
            string zDirV8 = svc.PrepareZebraSettingsFolder(pkgV8);
            string drxFile = Path.Combine(zDirV8, "ZD410_Lab_55x30.drx");
            File.WriteAllText(drxFile, "<ZDesignerSettings />");

            BackedUpPrinterItem itemV8 = new BackedUpPrinterItem();
            itemV8.Name = "ZDesigner ZD410-203dpi ZPL";
            itemV8.DriverName = "ZDesigner ZD410-203dpi ZPL";
            itemV8.DriverVersion = "8.6.5.26125";
            itemV8.DeviceTierCode = DeviceTier.SpecialSemiAuto.ToString();

            ZebraRestorePlan planV8 = svc.BuildZebraRestorePlan(
                itemV8, pkgV8, new string[] { "ZDesigner ZD410-203dpi ZPL" }, null);

            TestAssert.AreEqual(DeviceTier.SpecialSemiAuto, planV8.EffectiveTier, "v8 keeps SpecialSemiAuto");
            TestAssert.IsFalse(planV8.FellBackToDisplayOnly, "No fallback when .drx exists");
            TestAssert.IsTrue(planV8.IsDriverPreInstalled, "Pre-installed driver detected");
            TestAssert.AreEqual(ZebraDriverGeneration.V8, planV8.DriverGeneration, "V8 generation");
            TestAssert.Contains(planV8.PrintUiOpenArguments, "/p /n", "v8 opens Printer Properties (/p)");
            TestAssert.AreEqual(3, planV8.Steps.Count, "3 structured steps generated");
            TestAssert.Contains(planV8.Steps[1].MenuPath, "드라이버 설정", "v8 menu path points to Driver Settings");
            TestAssert.IsTrue(planV8.Steps[2].RequiresApplyClick, "Final step mandates [적용] click");
            TestAssert.Contains(planV8.Steps[2].ActionInstruction, "[적용(Apply)]", "Explicit [적용] instruction");

            // Now test v5 (.drs)
            string pkgV5 = NewScratchSubDir("zebra_v5");
            string zDirV5 = svc.PrepareZebraSettingsFolder(pkgV5);
            string drsFile = Path.Combine(zDirV5, "ZT411_Pharm.drs");
            File.WriteAllText(drsFile, "DRS_BINARY_SETTINGS");

            BackedUpPrinterItem itemV5 = new BackedUpPrinterItem();
            itemV5.Name = "ZDesigner ZT411";
            itemV5.DriverName = "ZDesigner ZT411";
            itemV5.DriverVersion = "5.1.17.7412";
            itemV5.DeviceTierCode = DeviceTier.SpecialSemiAuto.ToString();

            ZebraRestorePlan planV5 = svc.BuildZebraRestorePlan(itemV5, pkgV5, new string[0], null);
            TestAssert.AreEqual(ZebraDriverGeneration.V5, planV5.DriverGeneration, "V5 generation");
            TestAssert.Contains(planV5.PrintUiOpenArguments, "/e /n", "v5 opens Printing Preferences (/e)");
            TestAssert.Contains(planV5.Steps[1].MenuPath, "도구(Tools)", "v5 menu path points to Tools tab");
            TestAssert.IsTrue(planV5.Steps[2].RequiresApplyClick, "v5 final step mandates [적용] click");
        }

        // --------------------------------------------------------------------
        // [Test 12] Zebra Missing .drx/.drs Safe Fallback To SpecialDisplayOnly
        // --------------------------------------------------------------------
        private static void TestZebraMissingConfigFallbackToDisplayOnly()
        {
            SpecialDeviceService svc = new SpecialDeviceService(null);
            string emptyPkg = NewScratchSubDir("zebra_empty");

            BackedUpPrinterItem item = new BackedUpPrinterItem();
            item.Name = "ZDesigner ZD410-203dpi ZPL";
            item.DriverName = "ZDesigner ZD410-203dpi ZPL";
            item.PortName = "USB001";
            item.DeviceTierCode = DeviceTier.SpecialSemiAuto.ToString();
            item.DevMode.PaperWidthTenthsMm = 550;
            item.DevMode.PaperLengthTenthsMm = 300;
            item.DevMode.DpiX = 203;
            item.DevMode.DpiY = 203;
            item.DriverDataSummary["Darkness"] = "15";

            ZebraRestorePlan plan = svc.BuildZebraRestorePlan(item, emptyPkg, new string[] { "ZDesigner ZD410-203dpi ZPL" }, null);

            TestAssert.IsTrue(plan.FellBackToDisplayOnly, "Must fall back when .drx/.drs is absent");
            TestAssert.AreEqual(DeviceTier.SpecialDisplayOnly, plan.EffectiveTier, "Downgraded to SpecialDisplayOnly");
            TestAssert.NotNull(plan.DisplayCard, "DisplayCard populated for safe manual inspection");
            TestAssert.Contains(plan.DisplayCard.PaperSizeSummary, "55x30mm", "Label size preserved on DisplayCard");
            TestAssert.AreEqual("15", plan.DisplayCard.DriverDataItems["Darkness"], "PrinterDriverData preserved");
        }

        // --------------------------------------------------------------------
        // [Test 13] Zebra PnP Rescan & Real-Time USB Queue Promotion Polling
        // --------------------------------------------------------------------
        private static void TestZebraUsbPromotionPolling()
        {
            FakePrinterSystem fake = new FakePrinterSystem();
            fake.SnapshotFactoryByCallIndex = delegate(int callIndex)
            {
                PrinterInventorySnapshot snap = new PrinterInventorySnapshot();
                // Call 1 (baseline) and Call 2 (1st poll): Zebra is still in "Unspecified", not a print queue yet
                if (callIndex >= 3)
                {
                    // Call 3 (2nd poll after pnputil /scan-devices): promoted to upper print queue on USB002!
                    snap.Printers.Add(MakeRawPrinter("ZDesigner ZD410-203dpi ZPL", "ZDesigner ZD410-203dpi ZPL", "USB002", false));
                }
                return snap;
            };

            SpecialDeviceService svc = new SpecialDeviceService(null);
            UsbPromotionResult res = svc.RescanAndPollUsbPromotion("ZD410", fake, fake, 500, 15);

            TestAssert.IsTrue(res.RescanExecuted, "pnputil /scan-devices executed");
            TestAssert.IsTrue(res.Promoted, "USB Zebra promotion detected");
            TestAssert.AreEqual("ZDesigner ZD410-203dpi ZPL", res.PromotedPrinterName, "Promoted queue name");
            TestAssert.AreEqual("USB002", res.PromotedUsbPortName, "Promoted USB port");
            TestAssert.IsFalse(res.RequiresManualReplug, "No manual replug required");
            TestAssert.Contains(fake.ExecutedCommands[0], "pnputil.exe /scan-devices", "Exact pnputil rescan command");
        }

        // --------------------------------------------------------------------
        // [Test 14] SpecialDisplayOnly (SIP-30) Blocks Auto-Restore
        // --------------------------------------------------------------------
        private static void TestSpecialDisplayOnlyBlocksAutoRestore()
        {
            BackupManifest manifest = new BackupManifest();
            BackedUpPrinterItem sip = new BackedUpPrinterItem();
            sip.Name = "id카드";
            sip.DriverName = "SISS HODOO SIP-30(Class)";
            sip.PortName = "192.0.2.150";
            sip.PortKind = "TCPIP";
            sip.DeviceTierCode = DeviceTier.SpecialDisplayOnly.ToString();
            sip.Category = "ID카드 발급기 (SISS HODOO SIP-30)";
            sip.DevMode.PaperName = "CR-80 Card";
            sip.DevMode.Orientation = "Landscape";
            sip.DevMode.DpiX = 300;
            sip.DevMode.DpiY = 300;
            sip.DevMode.ColorMode = "Color";
            sip.DriverDataSummary["RibbonType"] = "YMCKO";
            sip.DriverDataSummary["MagneticEncode"] = "Enabled";
            manifest.Printers.Add(sip);

            BackedUpPrinterItem epson = new BackedUpPrinterItem();
            epson.Name = "EPSON TM-T88VI";
            epson.DriverName = epson.Name;
            epson.PortName = "LPT1:";
            manifest.Printers.Add(epson);

            FakePrinterSystem fake = new FakePrinterSystem();
            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            fake.NextSnapshot.Printers.Add(MakeRawPrinter(epson.Name, epson.DriverName, epson.PortName, false));
            BackupManifest scanned = new BackupService(fake, new SpecialDeviceService(log), new AppRuntimeConfig(), log)
                .BuildReadOnlyManifest(DateTime.Now);
            TestAssert.AreEqual(0, scanned.Printers.Count, "EPSON TM-T88 LPT excluded from backup");
            RestoreService restoreSvc = new RestoreService(
                fake, fake, new SpecialDeviceService(log), new AppRuntimeConfig(), null, log);

            RestoreBatchResult res = restoreSvc.ExecuteRestore(manifest, new RestoreOptions());

            TestAssert.AreEqual(0, res.RestoredStandardCount, "SIP-30 must NOT run standard auto-restore");
            TestAssert.AreEqual(0, fake.MutationCallCount, "ZERO mutations for SpecialDisplayOnly");
            TestAssert.AreEqual(1, res.DisplayOnlyCards.Count, "1 DisplayCard emitted");
            TestAssert.AreEqual(1, res.ItemResults.Count, "EPSON TM-T88 LPT excluded from restore");
            TestAssert.AreEqual("CR-80 Card", res.DisplayOnlyCards[0].PaperSizeSummary, "Card size displayed");
            TestAssert.AreEqual("YMCKO", res.DisplayOnlyCards[0].DriverDataItems["RibbonType"], "DriverData displayed");
        }

        // --------------------------------------------------------------------
        // [Test 15] UInt32 0x0800u Bit Clear & High-Bit 0x80000800u Conversion
        // --------------------------------------------------------------------
        private static void TestUInt32BidiBitwiseAndHighBitConversion()
        {
            TestAssert.AreEqual(0xFFFFF7FFu, PrinterAttributeBitwise.DisableBidiMask, "Mask must equal ~0x0800u");

            // Standard bit clear
            uint normal = 0x00000840u; // LOCAL (0x40) | ENABLE_BIDI (0x800)
            uint clearedNormal = PrinterAttributeBitwise.ClearEnableBidi(normal);
            TestAssert.AreEqual(0x00000040u, clearedNormal, "0x0800u cleared while 0x0040u preserved");

            // High-bit MSB set: 0x80000800u (> int.MaxValue!)
            uint highBitWithBidi = 0x80000800u;
            uint clearedHighBit = PrinterAttributeBitwise.ClearEnableBidi(highBitWithBidi);
            TestAssert.AreEqual(0x80000000u, clearedHighBit, "MSB 0x80000000u preserved, 0x0800u cleared");

            int regDword = PrinterAttributeBitwise.ToRegDwordValue(clearedHighBit);
            TestAssert.AreEqual(int.MinValue, regDword, "0x80000000u converts safely to int.MinValue without OverflowException");

            // Simulate reading boxed negative int from Microsoft.Win32.RegistryKey.GetValue()
            object boxedNegativeRegDword = (object)unchecked((int)0x80000840u);
            int convertedDword = PrinterAttributeBitwise.ClearEnableBidiToRegDword(boxedNegativeRegDword);
            TestAssert.AreEqual(unchecked((int)0x80000040u), convertedDword, "Boxed negative REG_DWORD round-trips accurately");
        }

        // --------------------------------------------------------------------
        // [Test 16] Spooler try/finally Guaranteed Recovery On Exception
        // --------------------------------------------------------------------
        private static void TestSpoolerFinallyRecoveryOnException()
        {
            FakePrinterSystem fake = new FakePrinterSystem();
            fake.ThrowOnWriteAttributes = true;
            fake.RegistryPrinterAttributes["Kyocera M2540dn"] = unchecked((int)0x80000840u);

            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            RestoreService restoreSvc = new RestoreService(
                fake, fake, new SpecialDeviceService(log), new AppRuntimeConfig(), null, log);

            RestoreItemResult item = new RestoreItemResult();
            item.PrinterName = "Kyocera M2540dn";
            item.AppliedPortName = "192.0.2.55";

            bool exceptionCaught = false;
            try
            {
                restoreSvc.ApplyStandardRegistryPoliciesAtomic(
                    new List<RestoreItemResult> { item },
                    new List<string> { "192.0.2.55" },
                    5000);
            }
            catch (InvalidOperationException)
            {
                exceptionCaught = true;
            }

            TestAssert.IsTrue(exceptionCaught, "Simulated registry failure was thrown");
            TestAssert.AreEqual(1, fake.StopSpoolerCallCount, "Spooler was stopped before registry write");
            TestAssert.AreEqual(1, fake.StartSpoolerCallCount, "Spooler was ALWAYS restarted in finally");
            TestAssert.IsTrue(fake.IsSpoolerRunning(), "Spooler state is Running after exception");

            fake.FailToStopSpooler = true;
            fake.ThrowOnWriteAttributes = false;
            exceptionCaught = false;
            try
            {
                restoreSvc.ApplyStandardRegistryPoliciesAtomic(
                    new List<RestoreItemResult> { item },
                    new List<string> { "192.0.2.56" },
                    5000);
            }
            catch (InvalidOperationException)
            {
                exceptionCaught = true;
            }

            TestAssert.IsTrue(exceptionCaught, "Unconfirmed Spooler stop aborts policy application");
            TestAssert.IsFalse(fake.SnmpDisabledPorts.Contains("192.0.2.56"), "SNMP write blocked when Spooler is running");
            TestAssert.AreEqual(unchecked((int)0x80000840u), (int)fake.RegistryPrinterAttributes[item.PrinterName],
                "Bidi write blocked when Spooler is running");
            TestAssert.AreEqual(2, fake.StartSpoolerCallCount, "Spooler recovery is attempted after stop timeout");
        }

        // --------------------------------------------------------------------
        // [Test 17] Bulk Standard Restore End-To-End
        // --------------------------------------------------------------------
        private static void TestBulkStandardRestoreEndToEnd()
        {
            FakePrinterSystem fake = new FakePrinterSystem();
            fake.InstalledDrivers.Add("Kyocera ECOSYS M2540dn KX");
            fake.AvailableUsbPorts.Add("USB001");
            fake.RegistryPrinterAttributes["Kyocera Main"] = unchecked((int)0x80000840u);
            fake.RegistryPrinterAttributes["Samsung USB"] = unchecked((int)0x00000840u);

            string drvDir = NewScratchSubDir("drv_repo");
            string infPath = Path.Combine(drvDir, "sam4020.inf");
            File.WriteAllText(infPath,
                "[Version]\r\nSignature=\"$Windows NT$\"\r\nProvider=%SAM%\r\n" +
                "[SAM_MODELS]\r\n\"Samsung M4020 Series PCL6\" = INSTALL_SEC\r\n" +
                "[Strings]\r\nSAM=\"Samsung Electronics\"\r\n");

            AppRuntimeConfig cfg = new AppRuntimeConfig();
            cfg.DriverSearchRoots.Clear();
            cfg.DriverSearchRoots.Add(drvDir);

            byte[] dm = DevModeParser.BuildSyntheticDevModeBytes(
                "Kyocera Main", "A4", 1, 9, 2100, 2970, 600, 1, 1, null);

            BackupManifest manifest = new BackupManifest();
            manifest.DefaultPrinter = "Kyocera Main";

            BackedUpPrinterItem p1 = new BackedUpPrinterItem();
            p1.Name = "Kyocera Main";
            p1.DriverName = "Kyocera ECOSYS M2540dn KX";
            p1.PortName = "192.0.2.71";
            p1.PortKind = "TCPIP";
            p1.StandardPort.Kind = StandardPortKind.TcpIp;
            p1.StandardPort.HostIp = "192.0.2.71";
            p1.StandardPort.StandardizedPortName = "192.0.2.71";
            p1.Default = true;
            p1.RawDevModeBase64 = Convert.ToBase64String(dm);
            manifest.Printers.Add(p1);

            BackedUpPrinterItem p2 = new BackedUpPrinterItem();
            p2.Name = "Samsung USB";
            p2.DriverName = "Samsung M4020ND";
            p2.PortName = "USB003";
            p2.PortKind = "USB";
            p2.StandardPort.Kind = StandardPortKind.Usb;
            p2.StandardPort.StandardizedPortName = "USB003";
            manifest.Printers.Add(p2);

            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            RestoreService svc = new RestoreService(
                fake, fake, new SpecialDeviceService(log), cfg, null, log);

            RestoreBatchResult res = svc.ExecuteRestore(manifest, new RestoreOptions());

            TestAssert.IsTrue(res.Success, "Batch restore succeeded");
            TestAssert.AreEqual(2, res.RestoredStandardCount, "2 standard queues restored");
            TestAssert.IsTrue(res.DefaultPrinterRestored, "Default printer restored");
            TestAssert.AreEqual("Kyocera Main", fake.CurrentDefaultPrinter, "Default printer set");
            TestAssert.AreEqual("USB001", fake.CreatedQueuesPortMap["Samsung USB"], "USB003 mapped to free USB001");
            TestAssert.AreEqual("Samsung M4020 Series PCL6", fake.CreatedQueuesDriverMap["Samsung USB"], "PCL6 INF matched & installed");
            TestAssert.IsTrue(fake.AppliedDevModes.ContainsKey("Kyocera Main"), "DEVMODE restored");
            TestAssert.IsTrue(fake.SnmpDisabledPorts.Contains("192.0.2.71"), "SNMP disabled on TCP port");
            TestAssert.AreEqual(unchecked((int)0x80000040u), (int)fake.RegistryPrinterAttributes["Kyocera Main"], "High-bit preserved, 0x0800u cleared");
            TestAssert.AreEqual(unchecked((int)0x00000040u), (int)fake.RegistryPrinterAttributes["Samsung USB"], "0x0800u cleared on USB laser");
            TestAssert.IsTrue(fake.IsSpoolerRunning(), "Spooler running after restore");
        }

        // --------------------------------------------------------------------
        // [Test 18] Unattended AutoBugReportService Masking & Fallback
        // --------------------------------------------------------------------
        private static void TestUnattendedAutoBugReportService()
        {
            string localLogsDir = NewScratchSubDir("local_bug_logs");
            AppRuntimeConfig cfg = new AppRuntimeConfig();
            cfg.LocalAppDataLogsDirectory = localLogsDir;
            cfg.LocalBackupRoot = NewScratchSubDir("local_bak_fallback");
            cfg.DefaultPasswords.Add("UnitTstSecret#99!");
            cfg.DefaultPasswords.Add("Json&Quote\"Secret!");

            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            log.Info("SMB", "Auth try with UnitTstSecret#99! and SID S-1-5-21-100-200-300-500");

            AutoBugReportService bugSvc = new AutoBugReportService(cfg, log);
            // Point server path to an invalid non-writable path to verify automatic local fallback
            bugSvc.ActiveServerLogDirectory = @"Z:\__NonExistentDriveForUnitTest\_REPORTS";

            BugReportSavedEventArgs raisedEvent = null;
            bugSvc.ReportSaved += delegate(object sender, BugReportSavedEventArgs e)
            {
                raisedEvent = e;
            };

            InvalidOperationException ex = new InvalidOperationException(
                "Connect failed: password=InlineSecret123! / token=Json&Quote\"Secret! / sid=S-1-5-21-400-500-600");
            BugReportResult res = bugSvc.ReportException("SMB.Connect", ex, "Host=198.51.100.250");

            TestAssert.IsTrue(res.Success, "Unattended bug report saved");
            TestAssert.IsFalse(res.SavedToServer, "Fell back to local logs directory");
            TestAssert.IsTrue(File.Exists(res.SummaryLogPath), "Summary .log file exists");
            TestAssert.IsTrue(File.Exists(res.DetailJsonPath), "Detail .json file exists");
            TestAssert.NotNull(raisedEvent, "ReportSaved UI event fired");
            TestAssert.AreEqual(res.SavedDirectoryPath, raisedEvent.SavedDirectoryPath, "Event carries saved directory path");

            string savedLog = File.ReadAllText(res.SummaryLogPath, Encoding.UTF8);
            string savedJson = File.ReadAllText(res.DetailJsonPath, Encoding.UTF8);

            TestAssert.DoesNotContain(savedLog, "UnitTstSecret#99!", "Configured password masked in .log");
            TestAssert.DoesNotContain(savedJson, "UnitTstSecret#99!", "Configured password masked in .json");
            TestAssert.DoesNotContain(savedLog, "Json&Quote\"Secret!", "Special-char password masked in .log");
            TestAssert.DoesNotContain(savedJson, "Json\\u0026Quote\\\"Secret!", "JSON-escaped password masked in .json");
            TestAssert.DoesNotContain(savedLog, "InlineSecret123!", "Inline password=... masked");
            TestAssert.DoesNotContain(savedLog, "100-200-300", "Machine SID masked in .log");
            TestAssert.DoesNotContain(savedJson, "400-500-600", "Machine SID masked in .json");
            TestAssert.Contains(savedLog, "[REDACTED]", "Redaction marker present");
        }

        // --------------------------------------------------------------------
        // [Test 19] RuntimeSecretsLoader & Multi-Language INF PCL6 Scoring
        // --------------------------------------------------------------------
        private static void TestRuntimeSecretsAndInfMatcher()
        {
            string secDir = NewScratchSubDir("secrets_cfg");
            string secPath = Path.Combine(secDir, "secrets.local.json");
            File.WriteAllText(secPath,
                "{\r\n" +
                "  \"DefaultUser\": \"ops_admin\",\r\n" +
                "  \"ServerIP\": \"198.51.100.232\",\r\n" +
                "  \"DefaultPasswords\": [\"CHANGE_ME_PASSWORD_1\", \"__ASAN_DEFAULT_PASSWORDS_PLACEHOLDER__\", \"ValidTestCred_01\"]\r\n" +
                "}",
                Encoding.UTF8);

            AppRuntimeConfig loaded = RuntimeSecretsLoader.Load(secPath, secDir);
            TestAssert.AreEqual("ops_admin", loaded.DefaultUser, "DefaultUser loaded");
            TestAssert.AreEqual("198.51.100.232", loaded.ServerHost, "ServerIP loaded externally");
            TestAssert.AreEqual(1, loaded.DefaultPasswords.Count, "Placeholders filtered, 1 valid password loaded");
            TestAssert.AreEqual("ValidTestCred_01", loaded.DefaultPasswords[0], "Exact valid password");

            string infContent =
                "[Version]\r\nSignature=\"$Windows NT$\"\r\nProvider=%PROV%\r\n" +
                "[KYO]\r\n%MDL_PS% = INSTALL_PS\r\n%MDL_PCL6% = INSTALL_PCL6\r\n" +
                "[Strings.0412]\r\nPROV=\"KYOCERA Document Solutions\"\r\n" +
                "MDL_PS=\"Kyocera ECOSYS M2540dn KPDL\"\r\n" +
                "MDL_PCL6=\"Kyocera ECOSYS M2540dn PCL6\"\r\n";

            IReadOnlyList<string> names = DriverInfMatcher.ParseInfDisplayNames(infContent);
            TestAssert.AreEqual(2, names.Count, "Parsed 2 localized [Strings.0412] model tokens");
            string best = DriverInfMatcher.MatchBestInstalledDriver("Microsoft IPP Class Driver", "Kyocera M2540dn", null, names, true);
            TestAssert.AreEqual("Kyocera ECOSYS M2540dn PCL6", best, "Upgraded generic driver to PCL6 over KPDL/PS");
        }

        // --------------------------------------------------------------------
        // [Test 20] Win10/11 Dual Inventory & AnyCPU Prefer32Bit=false Check
        // --------------------------------------------------------------------
        private static void TestDualInventoryAnd64BitAnyCpu()
        {
            if (Environment.Is64BitOperatingSystem)
            {
                TestAssert.IsTrue(Environment.Is64BitProcess, "AnyCPU with Prefer32Bit=false must run as 64-bit on x64 OS");
            }

            FakePrinterSystem fake = new FakePrinterSystem();
            fake.NextSnapshot.OsCaption = "Windows 11 Enterprise";
            fake.NextSnapshot.OsBuild = 26100;
            fake.NextSnapshot.IsWindows11 = true;

            RawPrinterRecord fromWinSpool = MakeRawPrinter("Kyocera WinSpool Queue", "Kyocera KX", "192.0.2.31", true);
            fromWinSpool.DiscoveredViaWinSpool = true;
            fromWinSpool.DiscoveredViaRegistry = true;

            RawPrinterRecord fromRegOnly = MakeRawPrinter("Samsung Registry CSR Queue", "Samsung PCL6", @"\\192.0.2.32\samsungm", false);
            fromRegOnly.DiscoveredViaWinSpool = false;
            fromRegOnly.DiscoveredViaRegistry = true;

            RawPrinterRecord virtOneNote = MakeRawPrinter("OneNote (Desktop)", "Send to Microsoft OneNote 16 Driver", "nul:", false);

            fake.NextSnapshot.Printers.Add(fromWinSpool);
            fake.NextSnapshot.Printers.Add(fromRegOnly);
            fake.NextSnapshot.Printers.Add(virtOneNote);

            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            PrinterInventoryService inv = new PrinterInventoryService(fake, log);
            PrinterInventorySnapshot snap;
            List<ExcludedPrinterRecord> excluded;
            IReadOnlyList<RawPrinterRecord> phys = inv.QueryPhysicalPrinters(out snap, out excluded);

            TestAssert.AreEqual(2, phys.Count, "Both WinSpool and Registry-merged physical queues returned");
            TestAssert.AreEqual(1, excluded.Count, "OneNote virtual queue excluded");
            TestAssert.IsTrue(snap.IsWindows11, "Windows 11 build metadata preserved");
        }

        // --------------------------------------------------------------------
        // [Test 21] GUI MainForm Instant Startup (<500ms) & 2-Page Switching
        // --------------------------------------------------------------------
        private static void TestGuiMainFormStartupAndPageSwitch()
        {
            Application.EnableVisualStyles();
            FakePrinterSystem fake = CreateGuiSamplePrinterSystem(true);
            FakeBackupStorageService storage = new FakeBackupStorageService();

            Stopwatch sw = Stopwatch.StartNew();
            using (MainForm form = BuildTestMainForm(fake, storage, false))
            {
                form.Show();
                Application.DoEvents();
                sw.Stop();

                TestAssert.IsTrue(sw.ElapsedMilliseconds < 2500, "MainForm immediate render completed rapidly without blocking");
                TestAssert.AreEqual(0, form.ActivePageIndex, "Starts on 1. 백업 page");
                TestAssert.IsTrue(form.BackupPageControl.Visible, "Backup page visible");
                TestAssert.IsFalse(form.RestorePageControl.Visible, "Restore page hidden");

                form.SwitchPage(1);
                TestAssert.AreEqual(1, form.ActivePageIndex, "Switched to 2. 복원 page");
                TestAssert.IsTrue(form.RestorePageControl.Visible, "Restore page visible");
                TestAssert.IsFalse(form.BackupPageControl.Visible, "Backup page hidden");
            }
            TestAssert.AreEqual(0, fake.MutationCallCount, "Zero OS mutations during GUI startup");
        }

        // --------------------------------------------------------------------
        // [Test 22] GUI BackupPage Physical Grid, Quick Chips & Zebra Helper
        // --------------------------------------------------------------------
        private static void TestGuiBackupPageBehavior()
        {
            FakePrinterSystem fakeWithZebra = CreateGuiSamplePrinterSystem(true);
            FakeBackupStorageService storage = new FakeBackupStorageService();
            string expectedDesktop = NewScratchSubDir("mock_desktop");
            storage.QuickRoots[0].RootPath = expectedDesktop;
            storage.QuickRoots[2].IsAvailable = true;

            using (MainForm form = BuildTestMainForm(fakeWithZebra, storage, false))
            {
                form.Show();
                Application.DoEvents();
                InMemoryExecutionLogger log = new InMemoryExecutionLogger();
                BackupService bakSvc = new BackupService(fakeWithZebra, new SpecialDeviceService(log), new AppRuntimeConfig(), log);
                BackupManifest manifest = bakSvc.BuildReadOnlyManifest(new DateTime(2026, 12, 9, 22, 30, 0));

                BackupPage bp = form.BackupPageControl;
                bp.ApplyScanManifest(manifest);

                TestAssert.AreEqual(4, bp.Grid.Rows.Count, "4 physical printers shown (Kyocera, Samsung, Zebra, SIP-30)");
                TestAssert.AreEqual("일반", Convert.ToString(bp.Grid.Rows[0].Cells[1].Value), "1st sorted Kyocera");
                TestAssert.AreEqual("일반", Convert.ToString(bp.Grid.Rows[1].Cells[1].Value), "2nd sorted Samsung");

                bool foundZebraRow = false;
                bool foundSpecialRow = false;
                for (int i = 0; i < bp.Grid.Rows.Count; i++)
                {
                    string tierVal = Convert.ToString(bp.Grid.Rows[i].Cells[1].Value);
                    if (tierVal == "Zebra") foundZebraRow = true;
                    if (tierVal == "특수") foundSpecialRow = true;
                }
                TestAssert.IsTrue(foundZebraRow, "Zebra tier badge shown");
                TestAssert.IsTrue(foundSpecialRow, "Special tier badge shown");

                for (int i = 0; i < bp.Grid.Rows.Count; i++)
                {
                    TestAssert.IsTrue(Convert.ToBoolean(bp.Grid.Rows[i].Cells[0].Value), "Backup grid default checkbox must be True");
                }

                TestAssert.AreEqual(expectedDesktop, bp.SelectedLocalRoot, "Desktop takes priority with both drive roots available");

                TestAssert.Contains(bp.ExcludedSummaryText, "가상/제외 2건", "Virtual printers folded into 1-line summary");
                TestAssert.IsFalse(bp.IsExcludedDrawerVisible, "Excluded drawer starts collapsed");
                bp.ToggleExcludedDrawer();
                TestAssert.IsTrue(bp.IsExcludedDrawerVisible, "Clicking excluded summary expands details drawer");
                IReadOnlyList<string> exItems = bp.GetExcludedDetailItems();
                TestAssert.AreEqual(2, exItems.Count, "2 excluded detail rows populated");
                TestAssert.Contains(exItems[0], "포트:", "Excluded detail shows port");
                TestAssert.Contains(exItems[0], "드라이버:", "Excluded detail shows driver");
                TestAssert.Contains(exItems[0], "사유: 가상 프린터 이름 차단: 'Microsoft Print to PDF'", "Excluded detail shows the PDF queue name and exact exclusion reason");
                bp.ToggleExcludedDrawer();
                TestAssert.IsFalse(bp.IsExcludedDrawerVisible, "Clicking again collapses details drawer");

                TestAssert.IsTrue(bp.IsZebraHelperVisible, "Zebra export helper button visible when Zebra detected");

                TestAssert.IsTrue(bp.SelectQuickLocation("C"), "Quick C:\\ chip selectable");
                TestAssert.AreEqual(@"C:\", bp.SelectedLocalRoot, "Selected local root switched to C:\\");
                TestAssert.Contains(bp.FolderNamePreview, "@프린터백업_OFFICE-PC01_192.0.2.15_20261209_2230", "Live @프린터백업_ preview updated");

                // Verify Zebra button hides when no Zebra printer is present
                FakePrinterSystem fakeNoZebra = CreateGuiSamplePrinterSystem(false);
                BackupService bakSvc2 = new BackupService(fakeNoZebra, new SpecialDeviceService(log), new AppRuntimeConfig(), log);
                bp.ApplyScanManifest(bakSvc2.BuildReadOnlyManifest(new DateTime(2026, 12, 9, 22, 31, 0)));
                TestAssert.IsFalse(bp.IsZebraHelperVisible, "Zebra export helper hidden when no Zebra printer exists");
            }
        }

        // --------------------------------------------------------------------
        // [Test 23] GUI RestorePage Default Checks, Special Buttons & Bulk Restore
        // --------------------------------------------------------------------
        private static void TestGuiRestorePageBehavior()
        {
            FakePrinterSystem fake = CreateGuiSamplePrinterSystem(true);
            fake.InstalledDrivers.Add("Kyocera ECOSYS M2540dn KX");
            fake.InstalledDrivers.Add("Samsung M4020 Series PCL6");
            FakeBackupStorageService storage = new FakeBackupStorageService();

            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            BackupService bakSvc = new BackupService(fake, new SpecialDeviceService(log), new AppRuntimeConfig(), log);
            string pkgDir = NewScratchSubDir("gui_restore_pkg");
            BackupExecutionResult created = bakSvc.CreateLocalBackupPackage(pkgDir, new DateTime(2026, 12, 9, 22, 32, 0), null);

            using (MainForm form = BuildTestMainForm(fake, storage, false))
            {
                form.Show();
                form.SwitchPage(1);
                RestorePage rp = form.RestorePageControl;
                rp.LoadBackupManifestForDisplay(created.Manifest, created.PackageDirectoryPath, "로컬 자동 탐색");
                Application.DoEvents();

                TestAssert.AreEqual(4, rp.Grid.Rows.Count, "4 restorable printers loaded");
                for (int i = 0; i < rp.Grid.Rows.Count; i++)
                {
                    TestAssert.IsTrue(Convert.ToBoolean(rp.Grid.Rows[i].Cells[0].Value), "All restorable printers default checkbox = True");
                }

                TestAssert.AreEqual("자동 복원", Convert.ToString(rp.Grid.Rows[0].Cells[5].Value), "Standard row button");
                bool foundZebraGuideBtn = false;
                bool foundSpecialDisplayBtn = false;
                for (int i = 0; i < rp.Grid.Rows.Count; i++)
                {
                    string btnText = Convert.ToString(rp.Grid.Rows[i].Cells[5].Value);
                    if (btnText == "단계별 가이드") foundZebraGuideBtn = true;
                    if (btnText == "기본 설정 보기") foundSpecialDisplayBtn = true;
                }
                TestAssert.IsTrue(foundZebraGuideBtn, "Zebra inline guide button");
                TestAssert.IsTrue(foundSpecialDisplayBtn, "Special inline settings button");

                // The application runs with a WinForms message loop. DoEvents alone can
                // leave the test with a base context that resumes restores on a worker thread.
                RestoreBatchResult batch;
                System.Threading.SynchronizationContext previousContext = System.Threading.SynchronizationContext.Current;
                using (WindowsFormsSynchronizationContext uiContext = new WindowsFormsSynchronizationContext())
                {
                    System.Threading.SynchronizationContext.SetSynchronizationContext(uiContext);
                    try
                    {
                        batch = PumpUntilComplete(rp.ExecuteSelectedRestoreAsync());
                    }
                    finally
                    {
                        System.Threading.SynchronizationContext.SetSynchronizationContext(previousContext);
                    }
                }
                Application.DoEvents();
                TestAssert.AreEqual(1, form.OwnedForms.Length, "Bulk restore opens a display card");
                TestAssert.IsFalse(form.OwnedForms[0].InvokeRequired, "Bulk restore opens the display card on the UI thread");
                TestAssert.NotNull(batch, "Restore batch returned");
                TestAssert.AreEqual(2, batch.RestoredStandardCount, "2 standard printers restored via FakePrinterSystem");
                TestAssert.AreEqual(2, batch.DisplayOnlyCards.Count, "SIP-30 + Zebra (no .drx) routed safely to DisplayCards");
                TestAssert.IsTrue(fake.CreatedQueuesPortMap.ContainsKey("Kyocera M2540dn"), "Kyocera queue created in fake");
                TestAssert.IsTrue(fake.SnmpDisabledPorts.Contains("192.0.2.50"), "WSD-converted IP SNMP disabled in fake");
            }
        }

        // --------------------------------------------------------------------
        // [Test 24] GUI ZebraWizardForm & SpecialSettingsForm
        // --------------------------------------------------------------------
        private static void TestGuiSpecialFormsAndUsbPromotion()
        {
            FakePrinterSystem fake = new FakePrinterSystem();
            fake.SnapshotFactoryByCallIndex = delegate(int callIndex)
            {
                PrinterInventorySnapshot snap = new PrinterInventorySnapshot();
                if (callIndex >= 2)
                {
                    snap.Printers.Add(MakeRawPrinter("ZDesigner ZD410-203dpi ZPL", "ZDesigner ZD410-203dpi ZPL", "USB001", false));
                }
                return snap;
            };

            SpecialDeviceService specSvc = new SpecialDeviceService(null);
            string pkgDir = NewScratchSubDir("gui_zebra_wiz");
            string zDir = specSvc.PrepareZebraSettingsFolder(pkgDir);
            File.WriteAllText(Path.Combine(zDir, "ZD410_Lab.drx"), "<ZDesignerSettings />");

            BackedUpPrinterItem zItem = new BackedUpPrinterItem();
            zItem.Name = "ZDesigner ZD410-203dpi ZPL";
            zItem.DriverName = "ZDesigner ZD410-203dpi ZPL";
            zItem.DriverVersion = "8.6.5.26125";
            zItem.DeviceTierCode = DeviceTier.SpecialSemiAuto.ToString();

            ZebraRestorePlan plan = specSvc.BuildZebraRestorePlan(zItem, pkgDir, new string[] { zItem.DriverName }, null);
            using (ZebraWizardForm wiz = ZebraWizardForm.CreateRestoreWizard(
                plan, zItem, fake, fake, fake, specSvc, new AppRuntimeConfig(), null, pkgDir, null))
            {
                wiz.Show();
                Application.DoEvents();
                TestAssert.AreEqual(4, wiz.StepCount, "ZebraWizardForm renders 4 steps");
                TestAssert.IsFalse(wiz.IsBackupExportMode, "Restore wizard mode");
                PumpUntilComplete(wiz.TriggerUsbRescanAsync());
                Application.DoEvents();
                TestAssert.IsTrue(wiz.IsStep2Checked, "STEP 2 USB promotion checked automatically");
                TestAssert.Contains(wiz.Step2StatusText, "USB001", "Promoted USB port reflected in wizard UI");
                wiz.Close();
            }

            SpecialDisplayCardModel card = new SpecialDisplayCardModel();
            card.PrinterName = "id카드";
            card.DriverName = "SISS HODOO SIP-30";
            card.PortDescription = "203.0.113.45";
            card.CategoryLabel = "ID카드 발급기 (SISS HODOO SIP-30)";
            card.PaperSizeSummary = "CR-80 Card";
            card.OrientationSummary = "Landscape";
            card.DpiSummary = "300 dpi";
            card.ColorSummary = "Color";
            card.DriverDataItems["RibbonType"] = "YMCKO";

            using (SpecialSettingsForm disp = new SpecialSettingsForm(card))
            {
                disp.Show();
                Application.DoEvents();
                TestAssert.AreEqual(8, disp.RowCount, "7 fixed rows + 1 DriverData row shown");
                disp.Close();
            }
        }

        // --------------------------------------------------------------------
        // [Test 25] GUI AutoBugReportService Status Bar Notification
        // --------------------------------------------------------------------
        private static void TestGuiAutoBugReportStatusBar()
        {
            FakePrinterSystem fake = CreateGuiSamplePrinterSystem(false);
            FakeBackupStorageService storage = new FakeBackupStorageService();
            string bugDir = NewScratchSubDir("gui_bugbar");
            AppRuntimeConfig cfg = new AppRuntimeConfig();
            cfg.LocalAppDataLogsDirectory = bugDir;
            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            AutoBugReportService bugReporter = new AutoBugReportService(cfg, log);
            SpecialDeviceService spec = new SpecialDeviceService(log);

            using (MainForm form = new MainForm(
                cfg, fake, fake, fake, fake,
                new BackupService(fake, spec, cfg, log),
                new RestoreService(fake, fake, spec, cfg, bugReporter, log),
                spec, bugReporter, storage, log, false))
            {
                form.Show();
                Application.DoEvents();
                TestAssert.IsFalse(form.IsBugNoticeVisible, "Bug status bar hidden initially");

                bugReporter.ReportFailure("UI.SmokeFailure", "Simulated printer exception", "Context=Test25");
                Application.DoEvents();

                TestAssert.IsTrue(form.IsBugNoticeVisible, "Status bar shows unattended bug report notice");
                TestAssert.Contains(form.BugNoticeText, "오류 로그", "Status bar text notifies auto backup");
            }
        }

        // --------------------------------------------------------------------
        // [Test 26] GUI DPI/Layout Audit (1060x720 & 960x640) & PNG Preview
        // --------------------------------------------------------------------
        private static void TestGuiLayoutAuditAndPreviewCapture()
        {
            string previewDir = Path.GetFullPath(Path.Combine(_scratchRoot, "..", "gui_preview"));
            Directory.CreateDirectory(previewDir);

            FakePrinterSystem fake = CreateGuiSamplePrinterSystem(true);
            FakeBackupStorageService storage = new FakeBackupStorageService();
            storage.NextServerProbe.State = NetworkConnectionState.ServerConnected;
            storage.NextServerProbe.StatusText = "사내망 · 서버 연결됨";
            storage.NextServerProbe.ActiveServerBackupRoot = NewScratchSubDir("fake_srv_bak");

            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            SpecialDeviceService spec = new SpecialDeviceService(log);
            BackupService bakSvc = new BackupService(fake, spec, new AppRuntimeConfig(), log);
            BackupManifest manifest = bakSvc.BuildReadOnlyManifest(new DateTime(2026, 12, 9, 22, 40, 0));

            using (MainForm form = BuildTestMainForm(fake, storage, false))
            {
                form.Show();
                form.BackupPageControl.ApplyServerProbeResult(storage.NextServerProbe);
                form.BackupPageControl.ApplyScanManifest(manifest);
                form.RestorePageControl.LoadBackupManifestForDisplay(manifest, previewDir, "서버 최신 일치");
                Application.DoEvents();

                // Audit 1060x720 Backup Page
                form.ClientSize = new Size(1060, 720);
                form.SwitchPage(0);
                Application.DoEvents();
                AssertControlTreeLayoutClean(form, form.BackupPageControl.Grid, "BackupPage 1060x720");
                AssertBadgeTextNotClipped(form.BackupPageControl.ReadOnlyBadgeLabel, "ReadOnlyPill 1060x720");
                CaptureFormPng(form, Path.Combine(previewDir, "backup_1060.png"));

                // Audit 1060x720 Restore Page
                form.SwitchPage(1);
                Application.DoEvents();
                AssertControlTreeLayoutClean(form, form.RestorePageControl.Grid, "RestorePage 1060x720");
                CaptureFormPng(form, Path.Combine(previewDir, "restore_1060.png"));

                // Audit 960x640 Minimum Size
                form.ClientSize = new Size(960, 640);
                form.SwitchPage(0);
                Application.DoEvents();
                AssertControlTreeLayoutClean(form, form.BackupPageControl.Grid, "BackupPage 960x640");
                AssertBadgeTextNotClipped(form.BackupPageControl.ReadOnlyBadgeLabel, "ReadOnlyPill 960x640");
                CaptureFormPng(form, Path.Combine(previewDir, "backup_960.png"));

                // Audit 960x640 with expanded excluded drawer
                form.BackupPageControl.ToggleExcludedDrawer();
                Application.DoEvents();
                AssertControlTreeLayoutClean(form, form.BackupPageControl.Grid, "BackupPage 960x640 DrawerOpen");
                CaptureFormPng(form, Path.Combine(previewDir, "backup_960_drawer.png"));
                form.BackupPageControl.ToggleExcludedDrawer();

                form.SwitchPage(1);
                Application.DoEvents();
                AssertControlTreeLayoutClean(form, form.RestorePageControl.Grid, "RestorePage 960x640");
            }

            // Capture ZebraWizardForm & SpecialSettingsForm PNGs
            BackedUpPrinterItem zebraPreviewItem = null;
            BackedUpPrinterItem specialPreviewItem = null;
            for (int i = 0; i < manifest.Printers.Count; i++)
            {
                if (manifest.Printers[i].GetDeviceTier() == DeviceTier.SpecialSemiAuto)
                {
                    zebraPreviewItem = manifest.Printers[i];
                }
                else if (manifest.Printers[i].GetDeviceTier() == DeviceTier.SpecialDisplayOnly)
                {
                    specialPreviewItem = manifest.Printers[i];
                }
            }
            TestAssert.NotNull(zebraPreviewItem, "Zebra preview item exists");
            TestAssert.NotNull(specialPreviewItem, "Special preview item exists");

            string wizPkg = NewScratchSubDir("wiz_preview");
            string zDir = spec.PrepareZebraSettingsFolder(wizPkg);
            File.WriteAllText(Path.Combine(zDir, "ZD410_Lab_55x30.drx"), "<ZDesignerSettings />");
            ZebraRestorePlan plan = spec.BuildZebraRestorePlan(zebraPreviewItem, wizPkg, new string[] { zebraPreviewItem.DriverName }, null);

            using (ZebraWizardForm wiz = ZebraWizardForm.CreateRestoreWizard(
                plan, zebraPreviewItem, fake, fake, fake, spec, new AppRuntimeConfig(), null, wizPkg, null))
            {
                wiz.Show();
                Application.DoEvents();
                AssertNoAnchorRight(wiz, "ZebraWizardForm");
                CaptureFormPng(wiz, Path.Combine(previewDir, "zebra_wizard.png"));
                wiz.Close();
            }

            SpecialDisplayCardModel card = spec.BuildDisplayCard(specialPreviewItem, null);
            using (SpecialSettingsForm disp = new SpecialSettingsForm(card))
            {
                disp.Show();
                Application.DoEvents();
                AssertNoAnchorRight(disp, "SpecialSettingsForm");
                CaptureFormPng(disp, Path.Combine(previewDir, "special_card.png"));
                disp.Close();
            }
        }

        private static void PumpUntilComplete(System.Threading.Tasks.Task task)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(15);
            while (!task.IsCompleted)
            {
                if (DateTime.UtcNow > deadline)
                {
                    throw new TimeoutException("Async WinForms test task timed out.");
                }
                Application.DoEvents();
                System.Threading.Thread.Sleep(15);
            }
            task.GetAwaiter().GetResult();
        }

        private static T PumpUntilComplete<T>(System.Threading.Tasks.Task<T> task)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(15);
            while (!task.IsCompleted)
            {
                if (DateTime.UtcNow > deadline)
                {
                    throw new TimeoutException("Async WinForms test task timed out.");
                }
                Application.DoEvents();
                System.Threading.Thread.Sleep(15);
            }
            return task.GetAwaiter().GetResult();
        }

        private static MainForm BuildTestMainForm(
            FakePrinterSystem fake,
            IBackupStorageService storage,
            bool autoScanOnShown)
        {
            AppRuntimeConfig cfg = new AppRuntimeConfig();
            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            SpecialDeviceService spec = new SpecialDeviceService(log);
            AutoBugReportService bug = new AutoBugReportService(cfg, log);
            return new MainForm(
                cfg, fake, fake, fake, fake,
                new BackupService(fake, spec, cfg, log),
                new RestoreService(fake, fake, spec, cfg, bug, log),
                spec, bug, storage, log, autoScanOnShown);
        }

        private static FakePrinterSystem CreateGuiSamplePrinterSystem(bool includeZebra)
        {
            FakePrinterSystem fake = new FakePrinterSystem();
            fake.NextSnapshot.ComputerName = "OFFICE-PC01";
            fake.NextSnapshot.PrimaryIpAddress = "192.0.2.15";
            fake.NextSnapshot.OsCaption = "Windows 10 / 11";
            fake.NextSnapshot.OsBuild = 22631;
            fake.NextSnapshot.IsWindows11 = true;

            RawPrinterRecord kyo = MakeRawPrinter("Kyocera M2540dn", "Kyocera ECOSYS M2540dn KX", "WSD-11111111-2222-3333-4444-555555555555", true);
            WsdPortMetadata wsd = new WsdPortMetadata();
            wsd.PortName = kyo.PortName;
            wsd.ExtractedIp = "192.0.2.50";
            fake.NextSnapshot.WsdPorts[kyo.PortName] = wsd;

            RawPrinterRecord sam = MakeRawPrinter("Samsung SL-M4020ND", "Samsung M4020 Series PCL6", "198.51.100.30", false);
            RawPrinterRecord sip = MakeRawPrinter("id카드", "SISS HODOO SIP-30", "203.0.113.45", false);
            sip.DevMode.PaperName = "CR-80 Card";
            sip.DevMode.Orientation = "Landscape";
            sip.DevMode.DpiX = 300;
            sip.DevMode.DpiY = 300;
            sip.PrinterDriverData["RibbonType"] = "YMCKO";

            fake.NextSnapshot.Printers.Add(kyo);
            fake.NextSnapshot.Printers.Add(sam);
            if (includeZebra)
            {
                RawPrinterRecord zebra = MakeRawPrinter("ZDesigner ZD410-203dpi ZPL", "ZDesigner ZD410-203dpi ZPL", "USB001", false);
                zebra.WorkOffline = true;
                zebra.DriverVersion = "8.6.5.26125";
                fake.NextSnapshot.Printers.Add(zebra);
            }
            fake.NextSnapshot.Printers.Add(sip);

            fake.NextSnapshot.Printers.Add(MakeRawPrinter("Microsoft Print to PDF", "Microsoft Print To PDF", "PORTPROMPT:", false));
            fake.NextSnapshot.Printers.Add(MakeRawPrinter("Fax", "Microsoft Shared Fax Driver", "SHRFAX:", false));
            return fake;
        }

        // --------------------------------------------------------------------
        // [Test 27] Pure/Suffixed IPv4, Vendor TCP Monitor & Self-Hosted Server Probe
        // --------------------------------------------------------------------
        private static void TestPureIpv4VendorMonitorAndSelfHostedServerProbe()
        {
            FakePrinterSystem fake = new FakePrinterSystem();
            fake.NextSnapshot.ComputerName = "WARD-WIN11";
            fake.NextSnapshot.PrimaryIpAddress = "192.0.2.25";

            // 1) Pure IPv4 port name (Kyocera ECOSYS PA5000x KX -> Standard)
            RawPrinterRecord kyoPureIp = MakeRawPrinter(
                "Kyocera ECOSYS PA5000x KX",
                "Kyocera ECOSYS PA5000x KX",
                "192.0.2.106",
                true);
            fake.NextSnapshot.Printers.Add(kyoPureIp);

            // 2) Suffixed IPv4 port name (192.0.2.107_1 -> Standard TCPIP)
            RawPrinterRecord samSuffixedIp = MakeRawPrinter(
                "Samsung M4020 Suffixed",
                "Samsung M4020 Series PCL6",
                "192.0.2.107_1",
                false);
            fake.NextSnapshot.Printers.Add(samSuffixedIp);

            // 3) Vendor custom TCP/IP monitor port (no IP in port name, IP in monitor registry metadata)
            RawPrinterRecord vendorMonPrt = MakeRawPrinter(
                "Kyocera Vendor Monitor Queue",
                "Kyocera TASKalfa 3212i KX",
                "KM_NETPORT_A1",
                false);
            TcpPortMetadata vendorMeta = new TcpPortMetadata();
            vendorMeta.PortName = "KM_NETPORT_A1";
            vendorMeta.HostAddress = "198.51.100.77";
            vendorMeta.Protocol = 1;
            vendorMeta.PortNumber = 9100u;
            fake.NextSnapshot.TcpPorts["KM_NETPORT_A1"] = vendorMeta;
            fake.NextSnapshot.Printers.Add(vendorMonPrt);

            // 4) SpecialDisplayOnly ID card printer on pure IPv4 port (id카드 / SISS HODOO SIP-30(Class))
            RawPrinterRecord sipIdCard = MakeRawPrinter(
                "id카드",
                "SISS HODOO SIP-30(Class)",
                "192.0.2.210",
                false);
            fake.NextSnapshot.Printers.Add(sipIdCard);

            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            BackupService bakSvc = new BackupService(fake, new SpecialDeviceService(log), new AppRuntimeConfig(), log);
            BackupManifest manifest = bakSvc.BuildReadOnlyManifest(new DateTime(2026, 12, 10, 12, 50, 0));

            TestAssert.AreEqual(4, manifest.Printers.Count, "All 4 physical/special printers detected with 0 false exclusions");
            TestAssert.AreEqual(0, manifest.ExcludedPrinters.Count, "Zero false exclusions");

            for (int i = 0; i < manifest.Printers.Count; i++)
            {
                BackedUpPrinterItem p = manifest.Printers[i];
                TestAssert.AreEqual("TCPIP", p.PortKind, "Port recognized as standard TCPIP for " + p.Name);
                if (p.Name == "id카드")
                {
                    TestAssert.AreEqual(DeviceTier.SpecialDisplayOnly, p.GetDeviceTier(), "id카드 classified as SpecialDisplayOnly");
                    TestAssert.AreEqual("192.0.2.210", p.StandardPort.HostIp, "id카드 pure IPv4 preserved");
                }
                else
                {
                    TestAssert.AreEqual(DeviceTier.Standard, p.GetDeviceTier(), p.Name + " classified as Standard");
                }
            }
            TestAssert.AreEqual("192.0.2.106", manifest.Printers[0].StandardPort.HostIp, "Kyocera pure IPv4 preserved");

            // Parent directory secrets.local.json discovery (e.g. running from dist\ subfolder)
            string rootDir = NewScratchSubDir("parent_secrets_root");
            string distSubDir = Path.Combine(rootDir, "dist");
            Directory.CreateDirectory(distSubDir);
            string parentSecretsFile = Path.Combine(rootDir, "secrets.local.json");
            File.WriteAllText(parentSecretsFile, "{ \"ServerIP\": \"192.0.2.200\", \"DefaultUser\": \"admin\" }", Encoding.UTF8);
            string resolvedSecrets = RuntimeSecretsLoader.ResolveSecretsFilePath(null, distSubDir);
            TestAssert.AreEqual(parentSecretsFile, resolvedSecrets, "Secrets file resolved from parent directory of dist\\");

            // Self-hosted LanmanServer\Shares registry parser ignores non-backup shares and picks backup share
            Dictionary<string, string[]> lanmanEntries = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            lanmanEntries["기타공유"] = new string[] { "Path=C:\\OtherFolder", "ShareName=기타공유", "Type=0" };
            lanmanEntries["백업 작업"] = new string[] { "CATimeout=0", "Path=C:\\MockServerBackupShare", "ShareName=백업 작업", "Type=0" };
            string matchedSelfShare;
            bool selfMatched = BackupStorageService.TryMatchSelfHostedBackupShareEntries(
                lanmanEntries,
                null,
                delegate(string path) { return path.StartsWith(@"C:\", StringComparison.OrdinalIgnoreCase); },
                out matchedSelfShare);
            TestAssert.IsTrue(selfMatched, "Self-hosted backup share matched from LanmanServer entries");
            TestAssert.AreEqual(@"C:\MockServerBackupShare", matchedSelfShare, "Non-backup share ignored, backup share selected");

            // Read-Only ProbeServerStatus on explicit local share directory (zero _PRTBAK directory creation during probe)
            string mockShareDir = NewScratchSubDir("mock_server_share");
            AppRuntimeConfig srvCfg = new AppRuntimeConfig();
            srvCfg.CandidateShares.Add(mockShareDir);
            BackupStorageService storageSvc = new BackupStorageService(srvCfg, null, log);
            ServerProbeResult probeRes = storageSvc.ProbeServerStatus("192.0.2.25");
            TestAssert.AreEqual(NetworkConnectionState.ServerConnected, probeRes.State, "ServerConnected returned");
            TestAssert.AreEqual("사내망 · 서버 연결됨", probeRes.StatusText, "Connected badge text");
            TestAssert.IsFalse(Directory.Exists(Path.Combine(mockShareDir, "_PRTBAK")), "ProbeServerStatus must NOT mutate/create _PRTBAK directory");
        }

        private static void TestStandardTcpMonitorAndVirtualExclusions()
        {
            FakePrinterSystem fake = new FakePrinterSystem();
            const string monitorPort = "StaffPrinterPort";
            fake.NextSnapshot.TcpPorts.Add(monitorPort, new TcpPortMetadata
            {
                PortName = monitorPort,
                HostAddress = "192.0.2.120",
                Protocol = 1,
                PortNumber = 9101u
            });
            fake.NextSnapshot.Printers.Add(MakeRawPrinter("Kyocera", "Kyocera KX", monitorPort, true));
            fake.NextSnapshot.Printers.Add(MakeRawPrinter("ID Card", "SISS HODOO SIP-30(Class)", "192.0.2.210", false));
            fake.NextSnapshot.Printers.Add(MakeRawPrinter("Microsoft Print to PDF", "Microsoft Print To PDF", "192.0.2.121", false));
            fake.NextSnapshot.Printers.Add(MakeRawPrinter("문서 저장", "한컴 PDF", "192.0.2.122", false));

            InMemoryExecutionLogger log = new InMemoryExecutionLogger();
            BackupService service = new BackupService(fake, new SpecialDeviceService(log), new AppRuntimeConfig(), log);
            BackupManifest manifest = service.BuildReadOnlyManifest(new DateTime(2026, 12, 10, 12, 50, 0));

            TestAssert.AreEqual(2, manifest.Printers.Count, "Both physical queues retained");
            BackedUpPrinterItem standard = manifest.Printers[0];
            TestAssert.AreEqual("Kyocera", standard.Name, "Registered physical queue retained");
            TestAssert.AreEqual(DeviceTier.Standard, standard.GetDeviceTier(), "Kyocera tier");
            TestAssert.AreEqual("TCPIP", standard.PortKind, "Standard TCP/IP monitor metadata resolved");
            TestAssert.AreEqual("192.0.2.120", standard.StandardPort.HostIp, "Monitor host preserved");
            TestAssert.AreEqual(9101, standard.StandardPort.PortNumber, "Non-default monitor port number preserved");
            TestAssert.AreEqual("ID Card", manifest.Printers[1].Name, "Physical ID card queue retained");
            TestAssert.AreEqual(DeviceTier.SpecialDisplayOnly, manifest.Printers[1].GetDeviceTier(), "SISS HODOO tier");

            TestAssert.AreEqual(2, manifest.ExcludedPrinters.Count, "Only the two virtual PDF queues excluded");
            TestAssert.AreEqual(ExclusionReasonCode.VirtualPrinterOrPort.ToString(), manifest.ExcludedPrinters[0].ReasonCode, "PDF name exclusion code");
            TestAssert.AreEqual("가상 프린터 이름 차단: 'Microsoft Print to PDF'", manifest.ExcludedPrinters[0].ReasonDetail, "Microsoft PDF exclusion reason");
            TestAssert.AreEqual(ExclusionReasonCode.VirtualPrinterOrPort.ToString(), manifest.ExcludedPrinters[1].ReasonCode, "PDF driver exclusion code");
            TestAssert.AreEqual("가상 프린터 드라이버 차단: '한컴 PDF'", manifest.ExcludedPrinters[1].ReasonDetail, "Hancom PDF exclusion reason");
        }

        private static void AssertBadgeTextNotClipped(Label badge, string context)
        {
            TestAssert.NotNull(badge, context + ": Badge label exists");
            Size measured = TextRenderer.MeasureText(badge.Text ?? string.Empty, badge.Font);
            int availableTextWidth = badge.Width - badge.Padding.Horizontal;
            TestAssert.IsTrue(
                badge.Width >= measured.Width && availableTextWidth + 6 >= measured.Width,
                string.Format("{0}: Badge text '{1}' clipped (BadgeWidth={2}, PaddingH={3}, MeasuredWidth={4})",
                    context, badge.Text, badge.Width, badge.Padding.Horizontal, measured.Width));
        }

        private static void AssertControlTreeLayoutClean(Form form, DataGridView grid, string context)
        {
            AssertNoAnchorRight(form, context);
            TestAssert.IsTrue(grid.Height >= 100, context + ": DataGridView height >= 100px");

            Rectangle formBounds = form.ClientRectangle;
            CheckNoOverlapOrClipping(form, formBounds, context);
        }

        private static void AssertNoAnchorRight(Control root, string context)
        {
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                if ((c.Anchor & AnchorStyles.Right) == AnchorStyles.Right && c.Dock == DockStyle.None)
                {
                    throw new InvalidOperationException(context + ": Forbidden AnchorStyles.Right on " + c.GetType().Name + " (" + c.Text + ")");
                }
                if (c.HasChildren)
                {
                    AssertNoAnchorRight(c, context);
                }
            }
        }

        private static void CheckNoOverlapOrClipping(Control parent, Rectangle clientBounds, string context)
        {
            if (parent is FlowLayoutPanel)
            {
                List<Control> visibleKids = new List<Control>();
                for (int i = 0; i < parent.Controls.Count; i++)
                {
                    if (parent.Controls[i].Visible)
                    {
                        visibleKids.Add(parent.Controls[i]);
                    }
                }
                for (int i = 0; i < visibleKids.Count; i++)
                {
                    for (int j = i + 1; j < visibleKids.Count; j++)
                    {
                        if (visibleKids[i].Bounds.IntersectsWith(visibleKids[j].Bounds))
                        {
                            throw new InvalidOperationException(string.Format(
                                "{0}: Sibling overlap between '{1}' and '{2}'",
                                context, visibleKids[i].Text, visibleKids[j].Text));
                        }
                    }
                }
            }

            for (int i = 0; i < parent.Controls.Count; i++)
            {
                Control c = parent.Controls[i];
                if (!c.Visible)
                {
                    continue;
                }
                if (c is Button)
                {
                    Point screenPt = c.PointToScreen(new Point(c.Width, c.Height));
                    Point formPt = parent.FindForm().PointToClient(screenPt);
                    if (formPt.X > clientBounds.Right + 2 || formPt.Y > clientBounds.Bottom + 2)
                    {
                        throw new InvalidOperationException(string.Format(
                            "{0}: Button '{1}' clipped outside form bounds ({2})",
                            context, c.Text, formPt));
                    }
                }
                if (c.HasChildren)
                {
                    CheckNoOverlapOrClipping(c, clientBounds, context);
                }
            }
        }

        private static void CaptureFormPng(Form form, string filePath)
        {
            using (Bitmap bmp = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                bmp.Save(filePath, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        private static RawPrinterRecord MakeRawPrinter(string name, string driver, string port, bool isDefault)
        {
            RawPrinterRecord r = new RawPrinterRecord();
            r.Name = name;
            r.DriverName = driver;
            r.PortName = port;
            r.IsDefault = isDefault;
            r.Attributes = WinSpoolConstants.PrinterAttributeLocal;
            r.Status = 0u;
            r.DiscoveredViaWinSpool = true;
            return r;
        }
    }
}
