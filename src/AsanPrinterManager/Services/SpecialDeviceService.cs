using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using AsanPrinterManager.Abstractions;
using AsanPrinterManager.Models;

namespace AsanPrinterManager.Services
{
    /// <summary>
    /// Classifies every physical printer into 3 tiers:
    /// 1) Standard (Kyocera, Samsung, HP, Canon, Epson, Brother, etc.)
    /// 2) SpecialSemiAuto (Zebra ZD410, ZT411, ZDesigner v5/v8/v10 with .drs/.drx workflow & PnP USB promotion polling)
    /// 3) SpecialDisplayOnly (SISS HODOO SIP-30 ID card, Sewoo, Bixolon, TM-T88, other barcode/label/medical equipment)
    /// </summary>
    public sealed class SpecialDeviceService
    {
        private static readonly Regex ZebraRegex = new Regex(
            @"(?i)(Zebra|ZDesigner|ZD410|ZD411|ZD420|ZD421|ZD620|ZT410|ZT411|ZT230|GK420|GX420|\bZBRN\b)",
            RegexOptions.Compiled);

        private static readonly Regex Sip30IdCardRegex = new Regex(
            @"(?i)(SIP-30|HODOO|SISS|^id카드$)",
            RegexOptions.Compiled);

        private static readonly Regex SewooRegex = new Regex(
            @"(?i)(SLK-TE|LK-TE|Sewoo|POS\s*PRINTER)",
            RegexOptions.Compiled);

        private static readonly Regex BixolonRegex = new Regex(
            @"(?i)(BIXOLON|SLP-TX|TX220|TX-220)",
            RegexOptions.Compiled);

        private static readonly Regex EpsonTmT88Regex = new Regex(
            @"(?i)(TM-?T88|TMT88)",
            RegexOptions.Compiled);

        private static readonly Regex OtherSpecialEquipmentRegex = new Regex(
            @"(?i)(Barcode|Label|\bTSC\b|SATO|Honeywell|Citizen|Dymo|Brother\s*QL|Datamax|Intermec|Godex|IDCOS|Thermal|Receipt|Card\s*Printer|진료카드|바코드|라벨)",
            RegexOptions.Compiled);

        private readonly IExecutionLogger _logger;

        public SpecialDeviceService(IExecutionLogger logger)
        {
            _logger = logger;
        }

        internal static bool IsExcludedEpsonLpt(string name, string driver, string port)
        {
            return !string.IsNullOrWhiteSpace(port) &&
                Regex.IsMatch(port, @"(?i)(^|,)\s*LPT\d+:?\s*(,|$)") &&
                EpsonTmT88Regex.IsMatch(name + " " + driver);
        }

        public SpecialClassificationResult Classify(
            string printerName,
            string driverName,
            string portName,
            string driverVersion,
            string driverInfPath)
        {
            SpecialClassificationResult res = new SpecialClassificationResult();
            string pName = printerName ?? string.Empty;
            string dName = driverName ?? string.Empty;
            string port = portName ?? string.Empty;
            string combined = string.Format("{0} | {1}", pName, dName);

            // Tier 2: SpecialSemiAuto (Zebra ZD410, ZT411, ZDesigner v5/v8/v10)
            if (ZebraRegex.IsMatch(combined))
            {
                res.Tier = DeviceTier.SpecialSemiAuto;
                res.ExcludeAutoRestore = true;
                if (Regex.IsMatch(combined, @"(?i)ZT410|ZT411"))
                {
                    res.SpecialSubType = "ZEBRA_ZT411";
                    res.DisplayLabel = "라벨 프린터 (Zebra ZT410/411)";
                }
                else if (Regex.IsMatch(combined, @"(?i)ZD410|ZD411"))
                {
                    res.SpecialSubType = "ZEBRA_ZD410";
                    res.DisplayLabel = "바코드 프린터 (Zebra ZD410/411)";
                }
                else
                {
                    res.SpecialSubType = "ZEBRA_ZDESIGNER";
                    res.DisplayLabel = "바코드/라벨 프린터 (Zebra ZDesigner)";
                }

                res.ZebraGeneration = DetectZebraGeneration(dName, driverVersion, driverInfPath);
                res.ExpectedZebraExtension = res.ZebraGeneration == ZebraDriverGeneration.V5 ? ".drs" : ".drx";
                return res;
            }

            // Tier 3: SpecialDisplayOnly (SIP-30 ID card, Sewoo, Bixolon, TM-T88, other special equipment)
            if (Sip30IdCardRegex.IsMatch(pName) || Sip30IdCardRegex.IsMatch(dName))
            {
                res.Tier = DeviceTier.SpecialDisplayOnly;
                res.SpecialSubType = "SIP30M_IDCARD";
                res.DisplayLabel = "ID카드 발급기 (SISS HODOO SIP-30)";
                res.ExcludeAutoRestore = true;
                return res;
            }

            if (SewooRegex.IsMatch(combined) || port.StartsWith("USBPOS", StringComparison.OrdinalIgnoreCase))
            {
                res.Tier = DeviceTier.SpecialDisplayOnly;
                res.SpecialSubType = "SEWOO_TE201";
                res.DisplayLabel = "네임바코드 프린터 (Sewoo SLK-TE201)";
                res.ExcludeAutoRestore = true;
                return res;
            }

            if (BixolonRegex.IsMatch(combined))
            {
                res.Tier = DeviceTier.SpecialDisplayOnly;
                res.SpecialSubType = "BIXOLON_TX220";
                res.DisplayLabel = "팔찌바코드 프린터 (BIXOLON TX220)";
                res.ExcludeAutoRestore = true;
                return res;
            }

            if (EpsonTmT88Regex.IsMatch(combined))
            {
                res.Tier = DeviceTier.SpecialDisplayOnly;
                res.SpecialSubType = "EPSON_TMT88";
                res.DisplayLabel = "영수증/처방 프린터 (EPSON TM-T88)";
                res.ExcludeAutoRestore = true;
                return res;
            }

            if (OtherSpecialEquipmentRegex.IsMatch(combined))
            {
                res.Tier = DeviceTier.SpecialDisplayOnly;
                res.SpecialSubType = "OTHER_SPECIAL";
                res.DisplayLabel = "특수 바코드/라벨/의료 장비";
                res.ExcludeAutoRestore = true;
                return res;
            }

            // Tier 1: Standard (Kyocera, Samsung, HP, Canon, Epson, Brother, Ricoh, Sindoh, Xerox, etc.)
            res.Tier = DeviceTier.Standard;
            res.SpecialSubType = "STANDARD";
            res.DisplayLabel = "일반 프린터";
            res.ExcludeAutoRestore = false;
            return res;
        }

        public static ZebraDriverGeneration DetectZebraGeneration(string driverName, string driverVersion, string driverInfPath)
        {
            string ver = (driverVersion ?? string.Empty).Trim();
            string drv = (driverName ?? string.Empty).Trim();
            string inf = (driverInfPath ?? string.Empty).Trim();

            if (ver.StartsWith("10.", StringComparison.Ordinal) ||
                Regex.IsMatch(drv, @"(?i)(\bv10\b|ZDesigner\s+v10)") ||
                Regex.IsMatch(inf, @"(?i)ZD10"))
            {
                return ZebraDriverGeneration.V10;
            }

            if (ver.StartsWith("8.", StringComparison.Ordinal) ||
                Regex.IsMatch(drv, @"(?i)(\bv8\b|ZDesigner\s+v8)") ||
                inf.EndsWith("ZDesigner.inf", StringComparison.OrdinalIgnoreCase) ||
                Regex.IsMatch(inf, @"(?i)ZD8"))
            {
                return ZebraDriverGeneration.V8;
            }

            if (ver.StartsWith("5.", StringComparison.Ordinal) ||
                Regex.IsMatch(drv, @"(?i)(\bv5\b|ZDesigner\s+v5)") ||
                inf.EndsWith("ZBRN.inf", StringComparison.OrdinalIgnoreCase) ||
                Regex.IsMatch(inf, @"(?i)(ZD5|\bZBRN\b)"))
            {
                return ZebraDriverGeneration.V5;
            }

            return ZebraDriverGeneration.Unknown;
        }

        public string PrepareZebraSettingsFolder(string packageRootDirectory)
        {
            if (string.IsNullOrWhiteSpace(packageRootDirectory))
            {
                throw new ArgumentException("백업 패키지 루트 경로가 비어 있습니다.", "packageRootDirectory");
            }
            string zebraDir = Path.Combine(packageRootDirectory, "ZebraSettings");
            if (!Directory.Exists(zebraDir))
            {
                Directory.CreateDirectory(zebraDir);
            }
            return zebraDir;
        }

        public bool OpenPrinterPropertiesDialog(string printerName, IProcessRunner processRunner)
        {
            if (string.IsNullOrWhiteSpace(printerName) || processRunner == null)
            {
                return false;
            }
            string escaped = printerName.Replace("\"", "\\\"");
            string args = string.Format("printui.dll,PrintUIEntry /p /n \"{0}\"", escaped);
            return processRunner.StartDetached("rundll32.exe", args);
        }

        public bool OpenPrintingPreferencesDialog(string printerName, IProcessRunner processRunner)
        {
            if (string.IsNullOrWhiteSpace(printerName) || processRunner == null)
            {
                return false;
            }
            string escaped = printerName.Replace("\"", "\\\"");
            string args = string.Format("printui.dll,PrintUIEntry /e /n \"{0}\"", escaped);
            return processRunner.StartDetached("rundll32.exe", args);
        }

        public IReadOnlyList<ZebraSettingFileInfo> DetectZebraSettingFiles(string directoryPath, string modelHint)
        {
            List<ZebraSettingFileInfo> found = new List<ZebraSettingFileInfo>();
            if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
            {
                return found;
            }

            string[] files;
            try
            {
                files = Directory.GetFiles(directoryPath, "*.*", SearchOption.AllDirectories);
            }
            catch
            {
                return found;
            }

            string modelToken = ExtractZebraModelToken(modelHint);
            List<ZebraSettingFileInfo> matchedModel = new List<ZebraSettingFileInfo>();
            List<ZebraSettingFileInfo> others = new List<ZebraSettingFileInfo>();

            for (int i = 0; i < files.Length; i++)
            {
                string ext = Path.GetExtension(files[i]);
                if (!string.Equals(ext, ".drx", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(ext, ".drs", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                ZebraSettingFileInfo info = new ZebraSettingFileInfo();
                info.FullPath = files[i];
                info.FileName = Path.GetFileName(files[i]);
                info.Extension = ext.ToLowerInvariant();
                info.ImpliedGeneration = info.Extension == ".drs"
                    ? ZebraDriverGeneration.V5
                    : ZebraDriverGeneration.V8;

                if (!string.IsNullOrEmpty(modelToken) &&
                    files[i].IndexOf(modelToken, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    matchedModel.Add(info);
                }
                else
                {
                    others.Add(info);
                }
            }

            found.AddRange(matchedModel);
            found.AddRange(others);
            return found;
        }

        public bool IsZebraDriverPreInstalled(
            string wantedDriverName,
            string printerName,
            IEnumerable<string> installedDrivers,
            out string matchedDriverName)
        {
            matchedDriverName = string.Empty;
            if (installedDrivers == null)
            {
                return false;
            }

            string modelToken = ExtractZebraModelToken(string.Format("{0} {1}", wantedDriverName, printerName));
            foreach (string drv in installedDrivers)
            {
                if (string.IsNullOrWhiteSpace(drv))
                {
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(wantedDriverName) &&
                    string.Equals(drv, wantedDriverName, StringComparison.OrdinalIgnoreCase))
                {
                    matchedDriverName = drv;
                    return true;
                }
                if (ZebraRegex.IsMatch(drv))
                {
                    if (string.IsNullOrEmpty(modelToken) ||
                        drv.IndexOf(modelToken, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        matchedDriverName = drv;
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// Runs software PnP rescan (pnputil /scan-devices) and polls Read-Only printer inventory
        /// until a USB Zebra printer promoted from "Unspecified" appears as an active print queue.
        /// </summary>
        public UsbPromotionResult RescanAndPollUsbPromotion(
            string modelHint,
            IReadOnlyPrinterProbe probe,
            IProcessRunner processRunner,
            int timeoutMilliseconds,
            int pollIntervalMilliseconds)
        {
            if (probe == null)
            {
                throw new ArgumentNullException("probe");
            }

            UsbPromotionResult result = new UsbPromotionResult();
            Stopwatch sw = Stopwatch.StartNew();

            PrinterInventorySnapshot baseline = probe.CaptureSnapshot();
            HashSet<string> baselineQueues = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < baseline.Printers.Count; i++)
            {
                baselineQueues.Add(baseline.Printers[i].Name);
            }

            if (processRunner != null)
            {
                ProcessRunResult scanRes = processRunner.Run("pnputil.exe", "/scan-devices", 15000);
                result.RescanExecuted = (scanRes != null);
            }

            string modelToken = ExtractZebraModelToken(modelHint);
            int maxWait = Math.Max(0, timeoutMilliseconds);
            int stepMs = Math.Max(10, pollIntervalMilliseconds);

            while (true)
            {
                result.PollAttempts++;
                PrinterInventorySnapshot current = probe.CaptureSnapshot();

                for (int i = 0; i < current.Printers.Count; i++)
                {
                    RawPrinterRecord rec = current.Printers[i];
                    if (rec == null || string.IsNullOrWhiteSpace(rec.PortName))
                    {
                        continue;
                    }
                    if (!rec.PortName.StartsWith("USB", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    string combined = string.Format("{0} {1}", rec.Name, rec.DriverName);
                    if (!ZebraRegex.IsMatch(combined))
                    {
                        continue;
                    }
                    bool matchesModel = string.IsNullOrEmpty(modelToken) ||
                                        combined.IndexOf(modelToken, StringComparison.OrdinalIgnoreCase) >= 0;
                    bool isNewQueue = !baselineQueues.Contains(rec.Name);

                    if (matchesModel && (isNewQueue || baseline.Printers.Count > 0))
                    {
                        // Promoted USB Zebra queue confirmed!
                        if (isNewQueue || matchesModel)
                        {
                            sw.Stop();
                            result.Promoted = true;
                            result.PromotedPrinterName = rec.Name;
                            result.PromotedUsbPortName = rec.PortName;
                            result.ElapsedMilliseconds = sw.ElapsedMilliseconds;
                            result.RequiresManualReplug = false;
                            result.SummaryMessage = string.Format(
                                "USB Zebra 프린터 큐 승격 확인: '{0}' (포트: {1})",
                                rec.Name,
                                rec.PortName);
                            return result;
                        }
                    }
                }

                if (sw.ElapsedMilliseconds >= maxWait)
                {
                    break;
                }
                Thread.Sleep(stepMs);
            }

            sw.Stop();
            result.Promoted = false;
            result.ElapsedMilliseconds = sw.ElapsedMilliseconds;
            result.RequiresManualReplug = true;
            result.SummaryMessage = "소프트웨어 PnP 재스캔 후에도 USB Zebra 프린터 큐가 감지되지 않았습니다. USB 케이블을 1회 분리 후 재연결해 주세요.";
            return result;
        }

        public SpecialDisplayCardModel BuildDisplayCard(BackedUpPrinterItem item, string customNotice)
        {
            SpecialDisplayCardModel card = new SpecialDisplayCardModel();
            if (item == null)
            {
                return card;
            }

            card.PrinterName = item.Name;
            card.DriverName = item.DriverName;
            card.CategoryLabel = string.IsNullOrWhiteSpace(item.Category) ? "특수 장비" : item.Category;
            card.PortDescription = !string.IsNullOrWhiteSpace(item.PortName) ? item.PortName : item.OriginalPortName;

            DevModeSummary dm = item.DevMode ?? new DevModeSummary();
            card.PaperSizeSummary = dm.FormatPaperDescription();
            card.OrientationSummary = dm.Orientation;
            card.DpiSummary = dm.FormatDpiDescription();
            card.ColorSummary = dm.ColorMode;
            card.NoticeMessage = string.IsNullOrWhiteSpace(customNotice)
                ? "억지 자동 복원으로 인한 드라이버/포트 손상을 방지하기 위해 Read-Only 인쇄 기본 설정 요약을 표시합니다."
                : customNotice;

            foreach (KeyValuePair<string, string> kv in item.DriverDataSummary)
            {
                card.DriverDataItems[kv.Key] = kv.Value;
            }
            return card;
        }

        /// <summary>
        /// Builds a version-aware Zebra semi-automatic restore plan (.drs for v5, .drx for v8/v10).
        /// Safely falls back to SpecialDisplayOnly when no .drx/.drs setting file exists.
        /// </summary>
        public ZebraRestorePlan BuildZebraRestorePlan(
            BackedUpPrinterItem item,
            string backupPackageDirectory,
            IEnumerable<string> installedDrivers,
            IEnumerable<string> additionalSearchDirectories)
        {
            if (item == null)
            {
                throw new ArgumentNullException("item");
            }

            ZebraRestorePlan plan = new ZebraRestorePlan();
            plan.PrinterName = item.Name;
            plan.DriverName = item.DriverName;

            string matchedDriver;
            plan.IsDriverPreInstalled = IsZebraDriverPreInstalled(item.DriverName, item.Name, installedDrivers, out matchedDriver);
            plan.MatchedInstalledDriverName = matchedDriver;

            ZebraSettingFileInfo settingFile = ResolveZebraSettingFile(item, backupPackageDirectory, additionalSearchDirectories);

            // Critical requirement: If no .drx/.drs exists, safely downgrade to SpecialDisplayOnly!
            if (settingFile == null || string.IsNullOrWhiteSpace(settingFile.FullPath) || !File.Exists(settingFile.FullPath))
            {
                plan.EffectiveTier = DeviceTier.SpecialDisplayOnly;
                plan.FellBackToDisplayOnly = true;
                plan.DisplayCard = BuildDisplayCard(
                    item,
                    "백업 패키지에 Zebra 설정 파일(.drx/.drs)이 존재하지 않아 SpecialDisplayOnly 안내 모드로 안전 전환되었습니다.");
                if (_logger != null)
                {
                    _logger.Warn("SpecialDevice", string.Format(
                        "Zebra '{0}': .drx/.drs 파일 미존재 -> SpecialDisplayOnly 폴백 적용",
                        item.Name));
                }
                return plan;
            }

            plan.EffectiveTier = DeviceTier.SpecialSemiAuto;
            plan.FellBackToDisplayOnly = false;
            plan.SettingFilePath = settingFile.FullPath;
            plan.SettingFileExtension = settingFile.Extension;

            ZebraDriverGeneration gen = ParseGenerationOrDetect(item);
            if (settingFile.Extension == ".drs")
            {
                gen = ZebraDriverGeneration.V5;
            }
            else if (gen == ZebraDriverGeneration.Unknown || gen == ZebraDriverGeneration.V5)
            {
                gen = ZebraDriverGeneration.V8;
            }
            plan.DriverGeneration = gen;

            string targetQueueName = !string.IsNullOrEmpty(matchedDriver) ? item.Name : item.Name;
            string escapedQueue = targetQueueName.Replace("\"", "\\\"");

            if (gen == ZebraDriverGeneration.V5)
            {
                plan.PrintUiOpenArguments = string.Format("printui.dll,PrintUIEntry /e /n \"{0}\"", escapedQueue);
                PopulateV5DrsSteps(plan, settingFile.FullPath);
            }
            else
            {
                plan.PrintUiOpenArguments = string.Format("printui.dll,PrintUIEntry /p /n \"{0}\"", escapedQueue);
                PopulateV8OrV10DrxSteps(plan, gen, settingFile.FullPath);
            }

            plan.DisplayCard = BuildDisplayCard(item, "Zebra 반자동 설정 가져오기(.drx/.drs) 대상입니다.");
            return plan;
        }

        private ZebraSettingFileInfo ResolveZebraSettingFile(
            BackedUpPrinterItem item,
            string backupPackageDirectory,
            IEnumerable<string> additionalSearchDirectories)
        {
            string hint = string.Format("{0} {1}", item.Name, item.DriverName);

            if (!string.IsNullOrWhiteSpace(backupPackageDirectory))
            {
                if (!string.IsNullOrWhiteSpace(item.ZebraConfigFileRelPath))
                {
                    string explicitFull = Path.Combine(backupPackageDirectory, item.ZebraConfigFileRelPath);
                    if (File.Exists(explicitFull))
                    {
                        string ext = Path.GetExtension(explicitFull).ToLowerInvariant();
                        if (ext == ".drx" || ext == ".drs")
                        {
                            ZebraSettingFileInfo info = new ZebraSettingFileInfo();
                            info.FullPath = explicitFull;
                            info.FileName = Path.GetFileName(explicitFull);
                            info.Extension = ext;
                            info.ImpliedGeneration = ext == ".drs" ? ZebraDriverGeneration.V5 : ZebraDriverGeneration.V8;
                            return info;
                        }
                    }
                }

                string[] subDirs = new string[]
                {
                    Path.Combine(backupPackageDirectory, "ZebraSettings"),
                    Path.Combine(backupPackageDirectory, "SpecialSettings"),
                    backupPackageDirectory
                };
                for (int i = 0; i < subDirs.Length; i++)
                {
                    IReadOnlyList<ZebraSettingFileInfo> hits = DetectZebraSettingFiles(subDirs[i], hint);
                    if (hits.Count > 0)
                    {
                        return hits[0];
                    }
                }
            }

            if (additionalSearchDirectories != null)
            {
                foreach (string extraDir in additionalSearchDirectories)
                {
                    IReadOnlyList<ZebraSettingFileInfo> hits = DetectZebraSettingFiles(extraDir, hint);
                    if (hits.Count > 0)
                    {
                        return hits[0];
                    }
                }
            }

            return null;
        }

        private static ZebraDriverGeneration ParseGenerationOrDetect(BackedUpPrinterItem item)
        {
            ZebraDriverGeneration parsed;
            if (!string.IsNullOrWhiteSpace(item.ZebraGeneration) &&
                Enum.TryParse(item.ZebraGeneration, true, out parsed) &&
                parsed != ZebraDriverGeneration.Unknown)
            {
                return parsed;
            }
            return DetectZebraGeneration(item.DriverName, item.DriverVersion, item.DriverInfPath);
        }

        private static void PopulateV5DrsSteps(ZebraRestorePlan plan, string drsPath)
        {
            ZebraStepItem s1 = new ZebraStepItem();
            s1.StepNumber = 1;
            s1.Title = "ZDesigner v5 인쇄 기본 설정 열기";
            s1.MenuPath = "인쇄 기본 설정(Printing Preferences) > 도구(Tools) 탭";
            s1.ActionInstruction = "열린 [인쇄 기본 설정] 창에서 상단 [도구(Tools)] 탭을 선택합니다.";
            s1.RequiresApplyClick = false;
            plan.Steps.Add(s1);

            ZebraStepItem s2 = new ZebraStepItem();
            s2.StepNumber = 2;
            s2.Title = "백업된 .drs 설정 파일 불러오기";
            s2.MenuPath = "도구(Tools) > 동작(Action) > 프린터 설정 불러오기(Load printer settings)";
            s2.ActionInstruction = string.Format(
                "[프린터 설정 불러오기]를 선택한 뒤 '{0}' 파일을 지정하고 [실행(Execute)]을 누릅니다.",
                drsPath);
            s2.RequiresApplyClick = false;
            plan.Steps.Add(s2);

            ZebraStepItem s3 = new ZebraStepItem();
            s3.StepNumber = 3;
            s3.Title = "[적용] 클릭으로 드라이버 설정 확정";
            s3.MenuPath = "인쇄 기본 설정 하단 [적용(Apply)] -> [확인(OK)]";
            s3.ActionInstruction = "설정 불러오기 직후 반드시 창 우측 하단의 [적용(Apply)] 버튼을 먼저 클릭한 뒤 [확인(OK)]을 눌러 마무리합니다.";
            s3.RequiresApplyClick = true;
            plan.Steps.Add(s3);
        }

        private static void PopulateV8OrV10DrxSteps(ZebraRestorePlan plan, ZebraDriverGeneration gen, string drxPath)
        {
            string verLabel = gen == ZebraDriverGeneration.V10 ? "ZDesigner v10" : "ZDesigner v8";

            ZebraStepItem s1 = new ZebraStepItem();
            s1.StepNumber = 1;
            s1.Title = verLabel + " 프린터 속성 > 드라이버 설정 탭 이동";
            s1.MenuPath = "프린터 속성(Printer Properties) > 드라이버 설정(Driver Settings) 탭";
            s1.ActionInstruction = "열린 [프린터 속성] 창에서 상단 [드라이버 설정(Driver Settings)] 탭을 클릭합니다.";
            s1.RequiresApplyClick = false;
            plan.Steps.Add(s1);

            ZebraStepItem s2 = new ZebraStepItem();
            s2.StepNumber = 2;
            s2.Title = "백업된 .drx 설정 파일 가져오기";
            s2.MenuPath = "드라이버 설정(Driver Settings) > 설정(Settings) > 가져오기(Import)";
            s2.ActionInstruction = string.Format(
                "좌측 [설정(Settings)] 메뉴에서 [가져오기(Import)] 버튼을 누르고 '{0}' 파일을 선택해 엽니다.",
                drxPath);
            s2.RequiresApplyClick = false;
            plan.Steps.Add(s2);

            ZebraStepItem s3 = new ZebraStepItem();
            s3.StepNumber = 3;
            s3.Title = "[적용] 클릭으로 라벨 규격·농도 확정";
            s3.MenuPath = "프린터 속성 하단 [적용(Apply)] -> [확인(OK)]";
            s3.ActionInstruction = ".drx 파일을 가져온 직후 반드시 창 하단 [적용(Apply)] 버튼을 클릭해 스풀러에 반영한 뒤 [확인(OK)]으로 창을 닫습니다.";
            s3.RequiresApplyClick = true;
            plan.Steps.Add(s3);
        }

        private static string ExtractZebraModelToken(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }
            Match m = Regex.Match(text, @"(?i)\b(ZD410|ZD411|ZD420|ZD421|ZD620|ZT410|ZT411|ZT230|GK420|GX420)\b");
            return m.Success ? m.Groups[1].Value.ToUpperInvariant() : string.Empty;
        }
    }
}
