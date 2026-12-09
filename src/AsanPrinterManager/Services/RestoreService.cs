using System;
using System.Collections.Generic;
using System.IO;
using AsanPrinterManager.Abstractions;
using AsanPrinterManager.Configuration;
using AsanPrinterManager.Models;
using AsanPrinterManager.Utilities;

namespace AsanPrinterManager.Services
{
    /// <summary>
    /// Bulk printer restore engine:
    /// - Enforces virtual printer blocking on restore input.
    /// - Restores Standard printers in bulk (Port -> Driver -> Queue -> DEVMODE -> SNMP=0 & uint ~0x0800u Bidi OFF).
    /// - Routes SpecialSemiAuto (Zebra) to version-specific .drx/.drs guide (or SpecialDisplayOnly fallback).
    /// - Routes SpecialDisplayOnly (SIP-30, Sewoo, Bixolon, TM-T88, etc.) to Read-Only Display Cards without half-baked mutation.
    /// - Guarantees Spooler restoration via strict try/finally around atomic registry policy updates.
    /// </summary>
    public sealed class RestoreService
    {
        private readonly IPrinterRestoreGateway _gateway;
        private readonly ISpoolerController _spoolerController;
        private readonly SpecialDeviceService _specialDeviceService;
        private readonly AppRuntimeConfig _config;
        private readonly AutoBugReportService _bugReporter;
        private readonly IExecutionLogger _logger;

        public RestoreService(
            IPrinterRestoreGateway gateway,
            ISpoolerController spoolerController,
            SpecialDeviceService specialDeviceService,
            AppRuntimeConfig config,
            AutoBugReportService bugReporter,
            IExecutionLogger logger)
        {
            if (gateway == null)
            {
                throw new ArgumentNullException("gateway");
            }
            if (spoolerController == null)
            {
                throw new ArgumentNullException("spoolerController");
            }
            _gateway = gateway;
            _spoolerController = spoolerController;
            _config = config ?? new AppRuntimeConfig();
            _logger = logger;
            _specialDeviceService = specialDeviceService ?? new SpecialDeviceService(logger);
            _bugReporter = bugReporter;
        }

        public RestoreBatchResult ExecuteRestore(BackupManifest manifest, RestoreOptions options)
        {
            if (manifest == null)
            {
                throw new ArgumentNullException("manifest");
            }
            RestoreOptions opts = options ?? new RestoreOptions();
            RestoreBatchResult batch = new RestoreBatchResult();

            HashSet<string> selectedFilter = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < opts.SelectedPrinterNames.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(opts.SelectedPrinterNames[i]))
                {
                    selectedFilter.Add(opts.SelectedPrinterNames[i].Trim());
                }
            }

            List<RestoreItemResult> standardRestoredItems = new List<RestoreItemResult>();
            List<string> tcpPortsToDisableSnmp = new List<string>();
            HashSet<string> claimedUsbPorts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < manifest.Printers.Count; i++)
            {
                BackedUpPrinterItem item = manifest.Printers[i];
                if (item == null || string.IsNullOrWhiteSpace(item.Name))
                {
                    continue;
                }

                // Mandatory virtual printer filter on restore path as well
                string virtualReason;
                if (PrinterFilter.IsVirtualPrinter(item.Name, item.DriverName, item.PortName, out virtualReason) ||
                    PrinterFilter.IsVirtualPrinter(item.Name, item.DriverName, item.OriginalPortName, out virtualReason))
                {
                    batch.Warnings.Add(virtualReason);
                    continue;
                }

                if (selectedFilter.Count > 0 && !selectedFilter.Contains(item.Name))
                {
                    continue;
                }
                if (SpecialDeviceService.IsExcludedEpsonLpt(item.Name, item.DriverName, item.OriginalPortName) ||
                    SpecialDeviceService.IsExcludedEpsonLpt(item.Name, item.DriverName, item.PortName))
                {
                    batch.Warnings.Add("EPSON TM-T88 LPT는 복원에서 제외했습니다. LPT 인식 상태를 확인해 주세요.");
                    continue;
                }

                DeviceTier tier = ResolveEffectiveInputTier(item);

                if (tier == DeviceTier.SpecialDisplayOnly)
                {
                    SpecialDisplayCardModel card = _specialDeviceService.BuildDisplayCard(item, null);
                    batch.DisplayOnlyCards.Add(card);

                    RestoreItemResult dispRes = new RestoreItemResult();
                    dispRes.PrinterName = item.Name;
                    dispRes.EffectiveTier = DeviceTier.SpecialDisplayOnly;
                    dispRes.Success = true;
                    dispRes.SkippedAutoRestore = true;
                    dispRes.DisplayCard = card;
                    dispRes.Message = "특수 장비(Display 전용): 억지 자동 복원을 차단하고 인쇄 기본 설정 요약 카드를 생성했습니다.";
                    batch.ItemResults.Add(dispRes);
                    continue;
                }

                if (tier == DeviceTier.SpecialSemiAuto)
                {
                    ZebraRestorePlan plan = _specialDeviceService.BuildZebraRestorePlan(
                        item,
                        opts.BackupPackagePath,
                        _gateway.GetInstalledDriverNames(),
                        _config.DriverSearchRoots);

                    RestoreItemResult semiRes = new RestoreItemResult();
                    semiRes.PrinterName = item.Name;
                    semiRes.EffectiveTier = plan.EffectiveTier;
                    semiRes.Success = true;
                    semiRes.SkippedAutoRestore = true;

                    if (plan.FellBackToDisplayOnly)
                    {
                        semiRes.DisplayCard = plan.DisplayCard;
                        semiRes.Message = "Zebra .drx/.drs 파일 미존재로 SpecialDisplayOnly 모드로 안전 폴백되었습니다.";
                        batch.DisplayOnlyCards.Add(plan.DisplayCard);
                    }
                    else
                    {
                        semiRes.SemiAutoPlan = plan;
                        semiRes.Message = string.Format(
                            "Zebra 반자동 복원 계획 생성 완료 ({0}, 파일: {1})",
                            plan.DriverGeneration,
                            Path.GetFileName(plan.SettingFilePath));
                        batch.SemiAutoPlans.Add(plan);
                    }

                    batch.ItemResults.Add(semiRes);
                    continue;
                }

                // Tier 1: Standard printer full automatic restore
                RestoreItemResult stdRes = RestoreSingleStandardPrinter(item, opts, claimedUsbPorts, tcpPortsToDisableSnmp);
                batch.ItemResults.Add(stdRes);
                if (stdRes.Success)
                {
                    batch.RestoredStandardCount++;
                    standardRestoredItems.Add(stdRes);
                }
                else
                {
                    batch.FailedStandardCount++;
                    batch.Warnings.Add(string.Format("[{0}] {1}", item.Name, stdRes.Message));
                    if (_bugReporter != null)
                    {
                        _bugReporter.ReportFailure("Restore.StandardPrinter", stdRes.Message, "Printer=" + item.Name);
                    }
                }
            }

            // Atomic Standard Policy Pass (SNMP Enabled = 0 + uint ~0x0800u Bidi OFF) with Spooler try/finally protection
            bool standardPoliciesApplied = true;
            if (standardRestoredItems.Count > 0 || tcpPortsToDisableSnmp.Count > 0)
            {
                try
                {
                    ApplyStandardRegistryPoliciesAtomic(
                        standardRestoredItems,
                        tcpPortsToDisableSnmp,
                        opts.SpoolerTimeoutMilliseconds);
                    batch.SpoolerRestoredToRunning = _spoolerController.IsSpoolerRunning();
                }
                catch (Exception ex)
                {
                    standardPoliciesApplied = false;
                    batch.SpoolerRestoredToRunning = _spoolerController.IsSpoolerRunning();
                    batch.Warnings.Add("표준 정책(SNMP/양방향) 적용 중 오류 발생: " + ex.Message);
                    if (_bugReporter != null)
                    {
                        _bugReporter.ReportException("Restore.AtomicStandardPolicy", ex, "Spooler protected via finally");
                    }
                }
            }
            else
            {
                batch.SpoolerRestoredToRunning = _spoolerController.IsSpoolerRunning();
            }

            // Default printer restoration
            if (opts.RestoreDefaultPrinter && !string.IsNullOrWhiteSpace(manifest.DefaultPrinter))
            {
                for (int i = 0; i < standardRestoredItems.Count; i++)
                {
                    if (string.Equals(standardRestoredItems[i].PrinterName, manifest.DefaultPrinter, StringComparison.OrdinalIgnoreCase))
                    {
                        batch.DefaultPrinterRestored = _gateway.SetDefaultPrinter(manifest.DefaultPrinter);
                        break;
                    }
                }
            }

            batch.Success = batch.FailedStandardCount == 0 && standardPoliciesApplied;
            return batch;
        }

        /// <summary>
        /// Stops Print Spooler, disables SNMP on TCP/IP ports, clears PRINTER_ATTRIBUTE_ENABLE_BIDI (0x0800u)
        /// using strongly-typed uint mask (~0x0800u = 0xFFFFF7FFu) and unchecked((int)val) REG_DWORD conversion,
        /// and ALWAYS restarts Print Spooler in the finally block.
        /// </summary>
        public void ApplyStandardRegistryPoliciesAtomic(
            IReadOnlyList<RestoreItemResult> restoredStandardPrinters,
            IReadOnlyList<string> tcpPorts,
            int spoolerTimeoutMilliseconds)
        {
            int timeout = spoolerTimeoutMilliseconds > 0 ? spoolerTimeoutMilliseconds : 10000;
            try
            {
                if (!_spoolerController.StopSpooler(timeout))
                {
                    throw new InvalidOperationException("인쇄 스풀러 중지를 확인하지 못해 표준 설정을 적용하지 않았습니다.");
                }

                if (tcpPorts != null)
                {
                    for (int i = 0; i < tcpPorts.Count; i++)
                    {
                        if (!string.IsNullOrWhiteSpace(tcpPorts[i]))
                        {
                            _gateway.DisableTcpPortSnmpInRegistry(tcpPorts[i]);
                        }
                    }
                }

                if (restoredStandardPrinters != null)
                {
                    for (int i = 0; i < restoredStandardPrinters.Count; i++)
                    {
                        RestoreItemResult item = restoredStandardPrinters[i];
                        if (item == null || string.IsNullOrWhiteSpace(item.PrinterName))
                        {
                            continue;
                        }

                        // Skip direct network connection queues (\\Server\Share) that have no local Printers\<Name> key
                        if (item.PrinterName.StartsWith(@"\\", StringComparison.Ordinal))
                        {
                            continue;
                        }

                        object rawRegValue = _gateway.ReadPrinterAttributesRegValue(item.PrinterName);
                        if (rawRegValue != null)
                        {
                            uint currentAttr = PrinterAttributeBitwise.FromRegDwordValue(rawRegValue);
                            uint updatedAttr = currentAttr & ~WinSpoolConstants.PrinterAttributeEnableBidi; // 0xFFFFF7FFu
                            int regDword = unchecked((int)updatedAttr);
                            _gateway.WritePrinterAttributesRegDword(item.PrinterName, regDword);
                            item.BidiDisabled = true;
                        }
                        if (tcpPorts != null && ContainsIgnoreCase(tcpPorts, item.AppliedPortName))
                        {
                            item.SnmpDisabled = true;
                        }
                    }
                }
            }
            finally
            {
                _spoolerController.StartSpooler(timeout);
            }

            if (!_spoolerController.IsSpoolerRunning())
            {
                throw new InvalidOperationException("인쇄 스풀러가 다시 시작되지 않았습니다.");
            }
        }

        /// <summary>
        /// Scans currently installed physical printers and applies standard policies (SNMP=0, Bidi=OFF)
        /// ONLY to DeviceTier.Standard printers, preserving SpecialSemiAuto/SpecialDisplayOnly devices.
        /// </summary>
        public RestoreBatchResult ApplyStandardPoliciesToInstalledPrinters(
            IReadOnlyPrinterProbe probe,
            int spoolerTimeoutMilliseconds)
        {
            if (probe == null)
            {
                throw new ArgumentNullException("probe");
            }

            RestoreBatchResult batch = new RestoreBatchResult();
            PrinterInventorySnapshot snap = probe.CaptureSnapshot();
            List<RestoreItemResult> standardItems = new List<RestoreItemResult>();
            List<string> tcpPorts = new List<string>();

            for (int i = 0; i < snap.Printers.Count; i++)
            {
                RawPrinterRecord rec = snap.Printers[i];
                if (rec == null || string.IsNullOrWhiteSpace(rec.Name))
                {
                    continue;
                }

                string virtReason;
                if (PrinterFilter.IsVirtualPrinter(rec.Name, rec.DriverName, rec.PortName, out virtReason))
                {
                    continue;
                }

                SpecialClassificationResult spec = _specialDeviceService.Classify(
                    rec.Name, rec.DriverName, rec.PortName, rec.DriverVersion, rec.DriverInfPath);
                if (spec.Tier != DeviceTier.Standard)
                {
                    RestoreItemResult skipped = new RestoreItemResult();
                    skipped.PrinterName = rec.Name;
                    skipped.EffectiveTier = spec.Tier;
                    skipped.Success = true;
                    skipped.SkippedAutoRestore = true;
                    skipped.Message = "특수 장비 보호: 양방향 설정을 변경하지 않고 유지했습니다.";
                    batch.ItemResults.Add(skipped);
                    continue;
                }

                RestoreItemResult itemRes = new RestoreItemResult();
                itemRes.PrinterName = rec.Name;
                itemRes.EffectiveTier = DeviceTier.Standard;
                itemRes.AppliedPortName = rec.PortName ?? string.Empty;
                itemRes.AppliedDriverName = rec.DriverName ?? string.Empty;
                itemRes.Success = true;
                standardItems.Add(itemRes);
                batch.ItemResults.Add(itemRes);

                if (!string.IsNullOrWhiteSpace(rec.PortName) &&
                    !rec.PortName.StartsWith("USB", StringComparison.OrdinalIgnoreCase) &&
                    !rec.PortName.StartsWith(@"\\", StringComparison.Ordinal) &&
                    !rec.PortName.StartsWith("WSD", StringComparison.OrdinalIgnoreCase))
                {
                    if (snap.TcpPorts.ContainsKey(rec.PortName) ||
                        !string.IsNullOrEmpty(NetworkAddressHelper.ExtractFirstUsableIPv4(rec.PortName, false)))
                    {
                        if (!ContainsIgnoreCase(tcpPorts, rec.PortName))
                        {
                            tcpPorts.Add(rec.PortName);
                        }
                    }
                }
            }

            if (standardItems.Count > 0 || tcpPorts.Count > 0)
            {
                try
                {
                    ApplyStandardRegistryPoliciesAtomic(standardItems, tcpPorts, spoolerTimeoutMilliseconds);
                    batch.RestoredStandardCount = standardItems.Count;
                    batch.SpoolerRestoredToRunning = _spoolerController.IsSpoolerRunning();
                    batch.Success = true;
                    if (_logger != null)
                    {
                        _logger.Info("Policy", string.Format(
                            "표준 설정(SNMP/양방향) 일괄 정리 완료: 일반 {0}대, TCP 포트 {1}개",
                            standardItems.Count,
                            tcpPorts.Count));
                    }
                }
                catch (Exception ex)
                {
                    batch.SpoolerRestoredToRunning = _spoolerController.IsSpoolerRunning();
                    batch.FailedStandardCount = standardItems.Count;
                    batch.Success = false;
                    batch.Warnings.Add("표준 설정 일괄 정리 중 오류: " + ex.Message);
                    if (_bugReporter != null)
                    {
                        _bugReporter.ReportException("Restore.ApplyStandardPoliciesToInstalledPrinters", ex, "Spooler protected via finally");
                    }
                }
            }
            else
            {
                batch.SpoolerRestoredToRunning = _spoolerController.IsSpoolerRunning();
                batch.Success = true;
            }

            return batch;
        }

        private RestoreItemResult RestoreSingleStandardPrinter(
            BackedUpPrinterItem item,
            RestoreOptions options,
            HashSet<string> claimedUsbPorts,
            List<string> tcpPortsToDisableSnmp)
        {
            RestoreItemResult res = new RestoreItemResult();
            res.PrinterName = item.Name;
            res.EffectiveTier = DeviceTier.Standard;

            try
            {
                StandardizedPortInfo portInfo = ResolveItemPortInfo(item);
                string appliedPort;
                string portErr;
                bool isDirectSharedConn = false;

                if (!PrepareTargetPort(item, portInfo, claimedUsbPorts, out appliedPort, out isDirectSharedConn, out portErr))
                {
                    res.Success = false;
                    res.Message = "포트 준비 실패: " + portErr;
                    return res;
                }
                res.AppliedPortName = appliedPort;

                if (portInfo.Kind == StandardPortKind.TcpIp && !ContainsIgnoreCase(tcpPortsToDisableSnmp, appliedPort))
                {
                    tcpPortsToDisableSnmp.Add(appliedPort);
                    res.SnmpDisabled = true;
                }

                string appliedDriver = item.DriverName;
                if (!isDirectSharedConn)
                {
                    string drvErr;
                    if (!ResolveOrInstallDriver(item, options.BackupPackagePath, out appliedDriver, out drvErr))
                    {
                        res.Success = false;
                        res.Message = "드라이버 매핑/설치 실패: " + drvErr;
                        return res;
                    }
                }
                res.AppliedDriverName = appliedDriver;

                string queueErr;
                if (!_gateway.EnsurePrinterQueue(item.Name, appliedDriver, appliedPort, isDirectSharedConn, out queueErr))
                {
                    res.Success = false;
                    res.Message = "프린터 큐 생성 실패: " + queueErr;
                    return res;
                }

                if (!string.IsNullOrWhiteSpace(item.RawDevModeBase64))
                {
                    try
                    {
                        byte[] dmBytes = Convert.FromBase64String(item.RawDevModeBase64);
                        string dmErr;
                        res.DevModeRestored = _gateway.ApplyDevMode(item.Name, dmBytes, out dmErr);
                    }
                    catch
                    {
                        res.DevModeRestored = false;
                    }
                }

                res.Success = true;
                res.Message = string.Format("복원 완료 (포트: {0}, 드라이버: {1})", appliedPort, appliedDriver);
                if (_logger != null)
                {
                    _logger.Info("Restore", string.Format("[{0}] {1}", item.Name, res.Message));
                }
                return res;
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.Message = "예외 발생: " + ex.Message;
                if (_bugReporter != null)
                {
                    _bugReporter.ReportException("Restore.SingleStandardPrinter", ex, "Printer=" + item.Name);
                }
                return res;
            }
        }

        private bool PrepareTargetPort(
            BackedUpPrinterItem item,
            StandardizedPortInfo portInfo,
            HashSet<string> claimedUsbPorts,
            out string appliedPortName,
            out bool isDirectSharedConnection,
            out string errorMessage)
        {
            appliedPortName = string.Empty;
            isDirectSharedConnection = false;
            errorMessage = string.Empty;

            if (portInfo.Kind == StandardPortKind.TcpIp)
            {
                string targetName = !string.IsNullOrWhiteSpace(portInfo.StandardizedPortName)
                    ? portInfo.StandardizedPortName
                    : portInfo.HostIp;
                portInfo.StandardizedPortName = targetName;
                if (!_gateway.EnsureTcpIpPort(portInfo, out errorMessage))
                {
                    return false;
                }
                appliedPortName = targetName;
                return true;
            }

            if (portInfo.Kind == StandardPortKind.SharedUnc)
            {
                string unc = !string.IsNullOrWhiteSpace(portInfo.ShareUncPath)
                    ? portInfo.ShareUncPath
                    : portInfo.StandardizedPortName;
                if (!_gateway.EnsureSharedUncAccessAndPort(unc, out errorMessage))
                {
                    return false;
                }
                appliedPortName = unc;
                isDirectSharedConnection = item.Name.StartsWith(@"\\", StringComparison.Ordinal);
                return true;
            }

            if (portInfo.Kind == StandardPortKind.Usb)
            {
                IReadOnlyList<string> availUsb = _gateway.GetAvailableUsbPorts();
                IReadOnlyList<string> assigned = _gateway.GetAssignedPrinterPorts();

                for (int i = 0; i < availUsb.Count; i++)
                {
                    string cand = availUsb[i];
                    if (!ContainsIgnoreCase(assigned, cand) && !claimedUsbPorts.Contains(cand))
                    {
                        claimedUsbPorts.Add(cand);
                        appliedPortName = cand;
                        return true;
                    }
                }

                if (!string.IsNullOrWhiteSpace(portInfo.StandardizedPortName) &&
                    _gateway.PortExists(portInfo.StandardizedPortName))
                {
                    appliedPortName = portInfo.StandardizedPortName;
                    return true;
                }

                errorMessage = "대상 PC에서 사용 가능한 미할당 USB 프린터 포트를 찾을 수 없습니다.";
                return false;
            }

            errorMessage = "지원되지 않는 포트 유형입니다: " + portInfo.OriginalPortName;
            return false;
        }

        private bool ResolveOrInstallDriver(
            BackedUpPrinterItem item,
            string backupPackagePath,
            out string resolvedDriverName,
            out string errorMessage)
        {
            resolvedDriverName = string.Empty;
            errorMessage = string.Empty;

            IReadOnlyList<string> installed = _gateway.GetInstalledDriverNames();
            string matchedInstalled = DriverInfMatcher.MatchBestInstalledDriver(
                item.DriverName,
                item.Name,
                item.WsdModelName,
                installed,
                true);

            if (!string.IsNullOrWhiteSpace(matchedInstalled))
            {
                resolvedDriverName = matchedInstalled;
                return true;
            }

            List<string> searchDirs = new List<string>();
            if (!string.IsNullOrWhiteSpace(backupPackagePath))
            {
                searchDirs.Add(Path.Combine(backupPackagePath, "ExportedDrivers", "Printers"));
                searchDirs.Add(Path.Combine(backupPackagePath, "Drivers"));
            }
            for (int i = 0; i < _config.DriverSearchRoots.Count; i++)
            {
                searchDirs.Add(_config.DriverSearchRoots[i]);
            }

            InfDriverCandidate infCand = DriverInfMatcher.FindBestInfCandidate(
                item.DriverName,
                item.Name,
                item.WsdModelName,
                searchDirs,
                true);

            if (infCand != null)
            {
                string installedName;
                if (_gateway.InstallDriverFromInf(infCand.InfPath, infCand.DisplayName, out installedName, out errorMessage))
                {
                    resolvedDriverName = installedName;
                    return true;
                }
            }

            if (!string.IsNullOrWhiteSpace(item.DriverName))
            {
                string fallbackInstalled;
                if (_gateway.InstallDriverFromInf(item.DriverInfPath, item.DriverName, out fallbackInstalled, out errorMessage))
                {
                    resolvedDriverName = fallbackInstalled;
                    return true;
                }
            }

            if (string.IsNullOrEmpty(errorMessage))
            {
                errorMessage = string.Format("'{0}' 드라이버와 일치하는 INF 패키지를 찾지 못했습니다.", item.DriverName);
            }
            return false;
        }

        private DeviceTier ResolveEffectiveInputTier(BackedUpPrinterItem item)
        {
            SpecialClassificationResult live = _specialDeviceService.Classify(
                item.Name,
                item.DriverName,
                item.PortName,
                item.DriverVersion,
                item.DriverInfPath);

            if (live.Tier != DeviceTier.Standard)
            {
                return live.Tier;
            }
            return item.GetDeviceTier();
        }

        private static StandardizedPortInfo ResolveItemPortInfo(BackedUpPrinterItem item)
        {
            if (item.StandardPort != null && item.StandardPort.Kind != StandardPortKind.Unknown)
            {
                return item.StandardPort;
            }

            StandardizedPortInfo fallback = new StandardizedPortInfo();
            fallback.OriginalPortName = item.OriginalPortName;
            fallback.StandardizedPortName = item.PortName;

            string host;
            string share;
            if (NetworkAddressHelper.TryParseUncShare(item.PortName, out host, out share))
            {
                fallback.Kind = StandardPortKind.SharedUnc;
                fallback.KindCode = "SHARED_UNC";
                fallback.ShareUncPath = string.Format(@"\\{0}\{1}", host, share);
                return fallback;
            }
            if (!string.IsNullOrWhiteSpace(item.PortName) &&
                item.PortName.StartsWith("USB", StringComparison.OrdinalIgnoreCase))
            {
                fallback.Kind = StandardPortKind.Usb;
                fallback.KindCode = "USB";
                return fallback;
            }

            string ip = NetworkAddressHelper.ExtractFirstUsableIPv4(item.PortName, false);
            if (!string.IsNullOrEmpty(ip))
            {
                fallback.Kind = StandardPortKind.TcpIp;
                fallback.KindCode = "TCPIP";
                fallback.HostIp = ip;
                return fallback;
            }

            return fallback;
        }

        private static bool ContainsIgnoreCase(IReadOnlyList<string> list, string target)
        {
            if (list == null || string.IsNullOrEmpty(target))
            {
                return false;
            }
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
