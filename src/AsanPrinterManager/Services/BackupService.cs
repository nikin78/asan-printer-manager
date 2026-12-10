using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using AsanPrinterManager.Abstractions;
using AsanPrinterManager.Configuration;
using AsanPrinterManager.Models;
using AsanPrinterManager.Utilities;

namespace AsanPrinterManager.Services
{
    /// <summary>
    /// Strict Read-Only printer backup engine:
    /// - Zero Spooler/SetPrinter/Registry/Port/TestPage mutations (enforced at compile time via IReadOnlyPrinterProbe).
    /// - Manufacturer priority screening: Kyocera -> Samsung -> Other physical vendors.
    /// - 3-axis port standardization (USB*, Standard TCP/IP, Shared \\IP\Share) + WSD conversion/exclusion.
    /// - Offline/error printers backed up ONLY for USB-connected queues.
    /// - Local top-sorted naming: @프린터백업_{PC명}_{IP}_{YYYYMMDD_HHMM} + legacy v1.x JSON backward compatibility.
    /// </summary>
    public sealed class BackupService
    {
        private readonly PrinterInventoryService _inventoryService;
        private readonly SpecialDeviceService _specialDeviceService;
        private readonly AppRuntimeConfig _config;
        private readonly IExecutionLogger _logger;

        public BackupService(
            IReadOnlyPrinterProbe readOnlyProbe,
            SpecialDeviceService specialDeviceService,
            AppRuntimeConfig config,
            IExecutionLogger logger)
        {
            if (readOnlyProbe == null)
            {
                throw new ArgumentNullException("readOnlyProbe");
            }
            _config = config ?? new AppRuntimeConfig();
            _logger = logger;
            _inventoryService = new PrinterInventoryService(readOnlyProbe, logger);
            _specialDeviceService = specialDeviceService ?? new SpecialDeviceService(logger);
        }

        public BackupManifest BuildReadOnlyManifest(DateTime timestampLocal)
        {
            PrinterInventorySnapshot snapshot;
            List<ExcludedPrinterRecord> excludedVirtuals;
            IReadOnlyList<RawPrinterRecord> physicalPrinters =
                _inventoryService.QueryPhysicalPrinters(out snapshot, out excludedVirtuals);

            BackupManifest manifest = new BackupManifest();
            manifest.SchemaVersion = "2.0";
            manifest.FormatVersion = 20;
            manifest.AppVersion = string.IsNullOrWhiteSpace(_config.AppVersion) ? "2.0.1" : _config.AppVersion;
            manifest.SourceComputer = snapshot.ComputerName;
            manifest.SourceIP = string.IsNullOrWhiteSpace(snapshot.PrimaryIpAddress) ? "NO_IP" : snapshot.PrimaryIpAddress;
            manifest.SourceOsName = snapshot.OsCaption;
            manifest.SourceOsBuild = snapshot.OsBuild;
            manifest.SourceIsWin11 = snapshot.IsWindows11;
            manifest.IsReadOnlyBackup = true;
            manifest.ExportedAt = timestampLocal.ToString("yyyy-MM-dd HH:mm:ss");
            manifest.PackageFolderName = NetworkAddressHelper.BuildTopSortedBackupFolderName(
                manifest.SourceComputer,
                manifest.SourceIP,
                timestampLocal);
            manifest.ExcludedVirtuals = excludedVirtuals.Count;

            for (int i = 0; i < excludedVirtuals.Count; i++)
            {
                manifest.ExcludedPrinters.Add(excludedVirtuals[i]);
            }

            List<BackedUpPrinterItem> accepted = new List<BackedUpPrinterItem>();
            Dictionary<string, StandardizedPortInfo> uniquePorts =
                new Dictionary<string, StandardizedPortInfo>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < physicalPrinters.Count; i++)
            {
                RawPrinterRecord raw = physicalPrinters[i];
                if (SpecialDeviceService.IsExcludedEpsonLpt(raw.Name, raw.DriverName, raw.PortName))
                {
                    AddNote(manifest, "Info", raw.Name, "EPSON TM-T88 LPT는 백업에서 제외했습니다. LPT 인식 상태를 확인해 주세요.");
                    continue;
                }

                // Step A: 3-axis port standardization & WSD extraction/conversion
                StandardizedPortInfo stdPort = StandardizePortReadOnly(raw, snapshot);
                if (stdPort.Kind == StandardPortKind.Unknown)
                {
                    ExcludedPrinterRecord exPort = new ExcludedPrinterRecord();
                    exPort.PrinterName = raw.Name;
                    exPort.DriverName = raw.DriverName;
                    exPort.PortName = raw.PortName;
                    exPort.ReasonCode = ExclusionReasonCode.UnconvertiblePort.ToString();
                    exPort.ReasonDetail = stdPort.ConversionNote;
                    manifest.ExcludedPrinters.Add(exPort);

                    AddNote(manifest, "Warning", raw.Name, stdPort.ConversionNote);
                    continue;
                }

                // Step B: Offline / Error rule -> Only USB-connected printers are backed up when offline/error!
                bool isOfflineOrError = raw.IsOfflineOrErrorState();
                bool usbOfflineAllowed = false;
                if (isOfflineOrError)
                {
                    if (stdPort.Kind == StandardPortKind.Usb)
                    {
                        usbOfflineAllowed = true;
                        AddNote(
                            manifest,
                            "Info",
                            raw.Name,
                            "오프라인/전원 꺼짐 상태이나 USB 연결 프린터이므로 백업 대상에 포함되었습니다.");
                    }
                    else
                    {
                        string offReason = string.Format(
                            "오프라인/사용 불가 상태의 네트워크·공유 프린터(포트: {0})는 단순 전원 꺼짐 판별 불가로 백업에서 제외되었습니다.",
                            stdPort.StandardizedPortName);

                        ExcludedPrinterRecord exOff = new ExcludedPrinterRecord();
                        exOff.PrinterName = raw.Name;
                        exOff.DriverName = raw.DriverName;
                        exOff.PortName = raw.PortName;
                        exOff.ReasonCode = ExclusionReasonCode.OfflineNonUsbPrinter.ToString();
                        exOff.ReasonDetail = offReason;
                        manifest.ExcludedPrinters.Add(exOff);

                        AddNote(manifest, "Warning", raw.Name, offReason);
                        continue;
                    }
                }

                // Step C: Special Device 3-tier classification & vendor priority
                SpecialClassificationResult spec = _specialDeviceService.Classify(
                    raw.Name,
                    raw.DriverName,
                    raw.PortName,
                    raw.DriverVersion,
                    raw.DriverInfPath);

                VendorPriority prio = DriverInfMatcher.GetVendorPriority(raw.Name, raw.DriverName, null);
                string vendorCode = DriverInfMatcher.DetectVendorCode(string.Format("{0} {1}", raw.DriverName, raw.Name));

                BackedUpPrinterItem item = new BackedUpPrinterItem();
                item.Name = raw.Name;
                item.DriverName = raw.DriverName;
                item.DriverVersion = raw.DriverVersion;
                item.DriverInfPath = raw.DriverInfPath;
                item.OriginalPortName = raw.PortName;
                item.PortName = stdPort.StandardizedPortName;
                item.PortKind = stdPort.KindCode;
                item.StandardPort = stdPort;
                item.ConnectionName = stdPort.Kind == StandardPortKind.SharedUnc ? stdPort.ShareUncPath : string.Empty;
                item.Default = raw.IsDefault;
                item.VendorName = vendorCode;
                item.VendorPriorityRank = (int)prio;
                item.DeviceTierCode = spec.Tier.ToString();
                item.SpecialSubType = spec.SpecialSubType;
                item.SpecialType = spec.SpecialSubType;
                item.Category = spec.DisplayLabel;
                item.ZebraGeneration = spec.ZebraGeneration.ToString();
                item.BackedUpWhileUsbOffline = usbOfflineAllowed;
                item.DevMode = raw.DevMode ?? new DevModeSummary();
                item.RawDevModeBase64 = (raw.RawDevModeBytes != null && raw.RawDevModeBytes.Length > 0)
                    ? Convert.ToBase64String(raw.RawDevModeBytes)
                    : string.Empty;

                foreach (KeyValuePair<string, string> kv in raw.PrinterDriverData)
                {
                    item.DriverDataSummary[kv.Key] = kv.Value;
                }

                if (stdPort.WasConvertedFromWsd)
                {
                    item.WsdTargetIp = stdPort.HostIp;
                    item.WsdTargetMode = stdPort.Kind == StandardPortKind.SharedUnc ? "SHARED_UNC" : "TCPIP";
                    item.WsdTargetShare = stdPort.ShareUncPath;
                    item.BackupStatusCode = "WsdConvert";
                    item.BackupStatusText = "WSD 표준화";
                    item.BackupReason = stdPort.ConversionNote;
                    AddNote(manifest, "Info", raw.Name, stdPort.ConversionNote);
                }
                else
                {
                    item.BackupReason = stdPort.ConversionNote;
                }

                accepted.Add(item);

                if (!string.IsNullOrEmpty(stdPort.StandardizedPortName) &&
                    !uniquePorts.ContainsKey(stdPort.StandardizedPortName))
                {
                    uniquePorts[stdPort.StandardizedPortName] = stdPort;
                }
            }

            // Step D: Manufacturer priority screening (Kyocera=1 -> Samsung=2 -> Other=3)
            accepted.Sort(ComparePrinterPriority);

            string resolvedDefault = string.Empty;
            for (int i = 0; i < accepted.Count; i++)
            {
                manifest.Printers.Add(accepted[i]);
                if (accepted[i].Default && string.IsNullOrEmpty(resolvedDefault))
                {
                    resolvedDefault = accepted[i].Name;
                }
            }
            manifest.DefaultPrinter = resolvedDefault;

            foreach (StandardizedPortInfo portInfo in uniquePorts.Values)
            {
                manifest.Ports.Add(portInfo);
            }

            if (_logger != null)
            {
                _logger.Info("Backup", string.Format(
                    "Strict Read-Only 백업 매니페스트 생성 완료: 백업 {0}대, 제외 {1}대 (패키지명: {2})",
                    manifest.Printers.Count,
                    manifest.ExcludedPrinters.Count,
                    manifest.PackageFolderName));
            }
            return manifest;
        }

        public BackupExecutionResult CreateLocalBackupPackage(
            string destinationRootDirectory,
            DateTime timestampLocal,
            string optionalZebraSettingsSourceDir)
        {
            BackupExecutionResult result = new BackupExecutionResult();
            if (string.IsNullOrWhiteSpace(destinationRootDirectory))
            {
                destinationRootDirectory = _config.LocalBackupRoot;
            }

            BackupManifest manifest = BuildReadOnlyManifest(timestampLocal);
            string packageDir = Path.Combine(destinationRootDirectory, manifest.PackageFolderName);
            Directory.CreateDirectory(packageDir);

            // Prepare ZebraSettings folder & attach .drx/.drs files if any SpecialSemiAuto printers exist
            for (int i = 0; i < manifest.Printers.Count; i++)
            {
                BackedUpPrinterItem item = manifest.Printers[i];
                if (item.GetDeviceTier() == DeviceTier.SpecialSemiAuto)
                {
                    string zebraDir = _specialDeviceService.PrepareZebraSettingsFolder(packageDir);
                    if (!string.IsNullOrWhiteSpace(optionalZebraSettingsSourceDir) &&
                        Directory.Exists(optionalZebraSettingsSourceDir))
                    {
                        IReadOnlyList<ZebraSettingFileInfo> files = _specialDeviceService.DetectZebraSettingFiles(
                            optionalZebraSettingsSourceDir,
                            string.Format("{0} {1}", item.Name, item.DriverName));
                        if (files.Count > 0)
                        {
                            string destFile = Path.Combine(zebraDir, files[0].FileName);
                            File.Copy(files[0].FullPath, destFile, true);
                            item.ZebraConfigFileRelPath = Path.Combine("ZebraSettings", files[0].FileName);
                        }
                    }
                }
            }

            string jsonPath = Path.Combine(packageDir, "PrinterBackup.json");
            string jsonText = JsonSerializerHelper.Serialize(manifest, true);
            File.WriteAllText(jsonPath, jsonText, new UTF8Encoding(false));

            result.Success = true;
            result.PackageFolderName = manifest.PackageFolderName;
            result.PackageDirectoryPath = packageDir;
            result.ManifestJsonPath = jsonPath;
            result.Manifest = manifest;
            return result;
        }

        public BackupExecutionResult CreateBackupPackageFromManifest(
            BackupManifest sourceManifest,
            IEnumerable<string> selectedPrinterNames,
            string destinationRootDirectory,
            DateTime timestampLocal,
            string optionalZebraSettingsSourceDir)
        {
            if (sourceManifest == null)
            {
                throw new ArgumentNullException("sourceManifest");
            }

            BackupExecutionResult result = new BackupExecutionResult();
            if (string.IsNullOrWhiteSpace(destinationRootDirectory))
            {
                destinationRootDirectory = _config.LocalBackupRoot;
            }

            HashSet<string> selectedSet = null;
            if (selectedPrinterNames != null)
            {
                selectedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string s in selectedPrinterNames)
                {
                    if (!string.IsNullOrWhiteSpace(s))
                    {
                        selectedSet.Add(s.Trim());
                    }
                }
            }

            BackupManifest filtered = new BackupManifest();
            filtered.SchemaVersion = sourceManifest.SchemaVersion;
            filtered.FormatVersion = sourceManifest.FormatVersion;
            filtered.AppVersion = string.IsNullOrWhiteSpace(sourceManifest.AppVersion)
                ? (string.IsNullOrWhiteSpace(_config.AppVersion) ? "2.0.1" : _config.AppVersion)
                : sourceManifest.AppVersion;
            filtered.SourceComputer = sourceManifest.SourceComputer;
            filtered.SourceIP = string.IsNullOrWhiteSpace(sourceManifest.SourceIP) ? "NO_IP" : sourceManifest.SourceIP;
            filtered.SourceOsName = sourceManifest.SourceOsName;
            filtered.SourceOsBuild = sourceManifest.SourceOsBuild;
            filtered.SourceIsWin11 = sourceManifest.SourceIsWin11;
            filtered.IsReadOnlyBackup = true;
            filtered.ExportedAt = timestampLocal.ToString("yyyy-MM-dd HH:mm:ss");
            filtered.PackageFolderName = NetworkAddressHelper.BuildTopSortedBackupFolderName(
                filtered.SourceComputer,
                filtered.SourceIP,
                timestampLocal);
            filtered.ExcludedVirtuals = sourceManifest.ExcludedVirtuals;

            if (sourceManifest.ExcludedPrinters != null)
            {
                for (int i = 0; i < sourceManifest.ExcludedPrinters.Count; i++)
                {
                    filtered.ExcludedPrinters.Add(sourceManifest.ExcludedPrinters[i]);
                }
            }

            Dictionary<string, StandardizedPortInfo> uniquePorts =
                new Dictionary<string, StandardizedPortInfo>(StringComparer.OrdinalIgnoreCase);
            string resolvedDefault = string.Empty;

            if (sourceManifest.Printers != null)
            {
                for (int i = 0; i < sourceManifest.Printers.Count; i++)
                {
                    BackedUpPrinterItem item = sourceManifest.Printers[i];
                    if (item == null || string.IsNullOrWhiteSpace(item.Name))
                    {
                        continue;
                    }
                    if (SpecialDeviceService.IsExcludedEpsonLpt(item.Name, item.DriverName, item.OriginalPortName) ||
                        SpecialDeviceService.IsExcludedEpsonLpt(item.Name, item.DriverName, item.PortName))
                    {
                        continue;
                    }
                    if (selectedSet != null && !selectedSet.Contains(item.Name))
                    {
                        continue;
                    }

                    filtered.Printers.Add(item);
                    if (item.Default && string.IsNullOrEmpty(resolvedDefault))
                    {
                        resolvedDefault = item.Name;
                    }

                    StandardizedPortInfo portInfo = item.StandardPort;
                    if (portInfo != null &&
                        !string.IsNullOrEmpty(portInfo.StandardizedPortName) &&
                        !uniquePorts.ContainsKey(portInfo.StandardizedPortName))
                    {
                        uniquePorts[portInfo.StandardizedPortName] = portInfo;
                    }
                }
            }

            filtered.DefaultPrinter = resolvedDefault;
            foreach (StandardizedPortInfo p in uniquePorts.Values)
            {
                filtered.Ports.Add(p);
            }

            if (sourceManifest.BackupNotes != null)
            {
                for (int i = 0; i < sourceManifest.BackupNotes.Count; i++)
                {
                    filtered.BackupNotes.Add(sourceManifest.BackupNotes[i]);
                }
            }

            string packageDir = Path.Combine(destinationRootDirectory, filtered.PackageFolderName);
            Directory.CreateDirectory(packageDir);

            for (int i = 0; i < filtered.Printers.Count; i++)
            {
                BackedUpPrinterItem item = filtered.Printers[i];
                if (item.GetDeviceTier() == DeviceTier.SpecialSemiAuto)
                {
                    string zebraDir = _specialDeviceService.PrepareZebraSettingsFolder(packageDir);
                    if (!string.IsNullOrWhiteSpace(optionalZebraSettingsSourceDir) &&
                        Directory.Exists(optionalZebraSettingsSourceDir))
                    {
                        IReadOnlyList<ZebraSettingFileInfo> files = _specialDeviceService.DetectZebraSettingFiles(
                            optionalZebraSettingsSourceDir,
                            string.Format("{0} {1}", item.Name, item.DriverName));
                        if (files.Count > 0)
                        {
                            string destFile = Path.Combine(zebraDir, files[0].FileName);
                            File.Copy(files[0].FullPath, destFile, true);
                            item.ZebraConfigFileRelPath = Path.Combine("ZebraSettings", files[0].FileName);
                        }
                    }
                }
            }

            string jsonPath = Path.Combine(packageDir, "PrinterBackup.json");
            string jsonText = JsonSerializerHelper.Serialize(filtered, true);
            File.WriteAllText(jsonPath, jsonText, new UTF8Encoding(false));

            if (_logger != null)
            {
                _logger.Info("Backup", string.Format(
                    "선택 백업 패키지 생성 완료: {0} ({1}대)",
                    packageDir,
                    filtered.Printers.Count));
            }

            result.Success = true;
            result.PackageFolderName = filtered.PackageFolderName;
            result.PackageDirectoryPath = packageDir;
            result.ManifestJsonPath = jsonPath;
            result.Manifest = filtered;
            return result;
        }

        /// <summary>
        /// Loads both v2.0 (@프린터백업_...) and legacy v1.x (FormatVersion 1..6, folder or .zip)
        /// backup packages while strictly blocking virtual printers on load.
        /// </summary>
        public BackupManifest LoadBackupManifest(string packageOrFilePath)
        {
            if (string.IsNullOrWhiteSpace(packageOrFilePath))
            {
                throw new ArgumentException("백업 경로가 비어 있습니다.", "packageOrFilePath");
            }

            string jsonContent = ReadManifestJsonFromPackage(packageOrFilePath);
            if (string.IsNullOrWhiteSpace(jsonContent))
            {
                throw new InvalidDataException("백업 경로에서 유효한 PrinterBackup.json을 찾을 수 없습니다: " + packageOrFilePath);
            }

            return ParseManifestJsonCompatible(jsonContent, _specialDeviceService);
        }

        public static BackupManifest ParseManifestJsonCompatible(string jsonContent, SpecialDeviceService specialService)
        {
            SpecialDeviceService classifier = specialService ?? new SpecialDeviceService(null);
            IDictionary<string, object> root = JsonSerializerHelper.DeserializeObjectGraph(jsonContent);
            int formatVer = JsonSerializerHelper.GetInt(root, "FormatVersion", 1);

            if (formatVer >= 20)
            {
                BackupManifest v2 = JsonSerializerHelper.Deserialize<BackupManifest>(jsonContent);
                if (v2 != null)
                {
                    FilterLoadedManifestPrinters(v2);
                    return v2;
                }
            }

            return MapLegacyV1Manifest(root, classifier);
        }

        private static BackupManifest MapLegacyV1Manifest(
            IDictionary<string, object> root,
            SpecialDeviceService classifier)
        {
            BackupManifest manifest = new BackupManifest();
            manifest.SchemaVersion = "1.x-compat";
            manifest.FormatVersion = JsonSerializerHelper.GetInt(root, "FormatVersion", 6);
            manifest.AppVersion = JsonSerializerHelper.GetString(root, "AppVersion", "1.0");
            manifest.SourceComputer = JsonSerializerHelper.GetString(root, "SourceComputer", string.Empty);
            manifest.SourceIP = JsonSerializerHelper.GetString(root, "SourceIP", "NO_IP");
            manifest.SourceOsName = JsonSerializerHelper.GetString(root, "SourceOsName", "Windows");
            manifest.SourceOsBuild = JsonSerializerHelper.GetInt(root, "SourceOsBuild", 0);
            manifest.SourceIsWin11 = JsonSerializerHelper.GetBool(root, "SourceIsWin11", false);
            manifest.ExportedAt = JsonSerializerHelper.GetString(root, "ExportedAt", string.Empty);
            manifest.DefaultPrinter = JsonSerializerHelper.GetString(root, "DefaultPrinter", string.Empty);

            Dictionary<string, IDictionary<string, object>> legacyPortsByName =
                new Dictionary<string, IDictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            List<IDictionary<string, object>> rawPorts = JsonSerializerHelper.GetObjectList(root, "Ports");
            for (int i = 0; i < rawPorts.Count; i++)
            {
                string pName = JsonSerializerHelper.GetString(rawPorts[i], "Name", string.Empty);
                if (!string.IsNullOrWhiteSpace(pName))
                {
                    legacyPortsByName[pName] = rawPorts[i];
                }
            }

            List<IDictionary<string, object>> rawPrinters = JsonSerializerHelper.GetObjectList(root, "Printers");
            for (int i = 0; i < rawPrinters.Count; i++)
            {
                IDictionary<string, object> p = rawPrinters[i];
                string name = JsonSerializerHelper.GetString(p, "Name", string.Empty);
                string drv = JsonSerializerHelper.GetString(p, "DriverName", string.Empty);
                string port = JsonSerializerHelper.GetString(p, "PortName", string.Empty);
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }
                if (SpecialDeviceService.IsExcludedEpsonLpt(name, drv, port))
                {
                    continue;
                }

                string virtReason;
                if (PrinterFilter.IsVirtualPrinter(name, drv, port, out virtReason))
                {
                    ExcludedPrinterRecord ex = new ExcludedPrinterRecord();
                    ex.PrinterName = name;
                    ex.DriverName = drv;
                    ex.PortName = port;
                    ex.ReasonCode = ExclusionReasonCode.VirtualPrinterOrPort.ToString();
                    ex.ReasonDetail = virtReason;
                    manifest.ExcludedPrinters.Add(ex);
                    continue;
                }

                string connName = JsonSerializerHelper.GetString(p, "ConnectionName", string.Empty);
                string portKind = JsonSerializerHelper.GetString(p, "PortKind", string.Empty);
                string wsdIp = JsonSerializerHelper.GetString(p, "WsdTargetIp", string.Empty);
                string wsdShare = JsonSerializerHelper.GetString(p, "WsdTargetShare", string.Empty);

                StandardizedPortInfo stdPort = ConvertLegacyPort(port, portKind, connName, wsdIp, wsdShare, legacyPortsByName);
                if (stdPort.Kind == StandardPortKind.Unknown)
                {
                    ExcludedPrinterRecord exPort = new ExcludedPrinterRecord();
                    exPort.PrinterName = name;
                    exPort.DriverName = drv;
                    exPort.PortName = port;
                    exPort.ReasonCode = ExclusionReasonCode.UnconvertiblePort.ToString();
                    exPort.ReasonDetail = stdPort.ConversionNote;
                    manifest.ExcludedPrinters.Add(exPort);
                    continue;
                }

                SpecialClassificationResult spec = classifier.Classify(name, drv, port, string.Empty, string.Empty);
                VendorPriority prio = DriverInfMatcher.GetVendorPriority(name, drv, JsonSerializerHelper.GetString(p, "WsdModelName", null));

                BackedUpPrinterItem item = new BackedUpPrinterItem();
                item.Name = name;
                item.DriverName = drv;
                item.OriginalPortName = port;
                item.PortName = stdPort.StandardizedPortName;
                item.PortKind = stdPort.KindCode;
                item.StandardPort = stdPort;
                item.ConnectionName = connName;
                item.Default = JsonSerializerHelper.GetBool(p, "Default", false);
                item.VendorName = DriverInfMatcher.DetectVendorCode(string.Format("{0} {1}", drv, name));
                item.VendorPriorityRank = (int)prio;
                item.DeviceTierCode = spec.Tier.ToString();
                item.SpecialSubType = spec.SpecialSubType;
                item.SpecialType = JsonSerializerHelper.GetString(p, "SpecialType", spec.SpecialSubType);
                item.Category = JsonSerializerHelper.GetString(p, "Category", spec.DisplayLabel);
                item.SpecialDatFile = JsonSerializerHelper.GetString(p, "SpecialDatFile", string.Empty);
                item.SpecialRegFile = JsonSerializerHelper.GetString(p, "SpecialRegFile", string.Empty);
                item.WsdTargetIp = wsdIp;
                item.WsdModelName = JsonSerializerHelper.GetString(p, "WsdModelName", string.Empty);
                item.WsdTargetMode = JsonSerializerHelper.GetString(p, "WsdTargetMode", string.Empty);
                item.WsdTargetShare = wsdShare;
                item.BackupStatusCode = JsonSerializerHelper.GetString(p, "BackupStatusCode", "Healthy");
                item.BackupStatusText = JsonSerializerHelper.GetString(p, "BackupStatusText", "정상");
                item.BackupReason = JsonSerializerHelper.GetString(p, "BackupReason", string.Empty);

                manifest.Printers.Add(item);
                manifest.Ports.Add(stdPort);
            }

            manifest.Printers.Sort(ComparePrinterPriority);
            return manifest;
        }

        private static void FilterLoadedManifestPrinters(BackupManifest manifest)
        {
            if (manifest == null)
            {
                return;
            }
            for (int i = manifest.Printers.Count - 1; i >= 0; i--)
            {
                BackedUpPrinterItem item = manifest.Printers[i];
                if (item != null &&
                    (SpecialDeviceService.IsExcludedEpsonLpt(item.Name, item.DriverName, item.OriginalPortName) ||
                     SpecialDeviceService.IsExcludedEpsonLpt(item.Name, item.DriverName, item.PortName)))
                {
                    manifest.Printers.RemoveAt(i);
                    continue;
                }
                string virtReason = string.Empty;
                if (item == null ||
                    PrinterFilter.IsVirtualPrinter(item.Name, item.DriverName, item.PortName, out virtReason) ||
                    PrinterFilter.IsVirtualPrinter(item.Name, item.DriverName, item.OriginalPortName, out virtReason))
                {
                    if (item != null)
                    {
                        ExcludedPrinterRecord ex = new ExcludedPrinterRecord();
                        ex.PrinterName = item.Name;
                        ex.DriverName = item.DriverName;
                        ex.PortName = !string.IsNullOrEmpty(item.OriginalPortName) ? item.OriginalPortName : item.PortName;
                        ex.ReasonCode = ExclusionReasonCode.VirtualPrinterOrPort.ToString();
                        ex.ReasonDetail = virtReason;
                        manifest.ExcludedPrinters.Add(ex);
                    }
                    manifest.Printers.RemoveAt(i);
                }
            }
        }

        private static StandardizedPortInfo ConvertLegacyPort(
            string portName,
            string portKind,
            string connectionName,
            string wsdIp,
            string wsdShare,
            Dictionary<string, IDictionary<string, object>> legacyPorts)
        {
            StandardizedPortInfo info = new StandardizedPortInfo();
            info.OriginalPortName = portName ?? string.Empty;

            string uncCandidate = !string.IsNullOrWhiteSpace(connectionName) ? connectionName :
                                  (!string.IsNullOrWhiteSpace(wsdShare) ? wsdShare : portName);
            string uncHost;
            string uncShare;
            if (NetworkAddressHelper.TryParseUncShare(uncCandidate, out uncHost, out uncShare))
            {
                info.Kind = StandardPortKind.SharedUnc;
                info.KindCode = "SHARED_UNC";
                info.ShareUncPath = string.Format(@"\\{0}\{1}", uncHost, uncShare);
                info.StandardizedPortName = info.ShareUncPath;
                info.WasConvertedFromWsd = !string.IsNullOrWhiteSpace(wsdShare);
                return info;
            }

            string cleanPort = (portName ?? string.Empty).Trim().TrimEnd(':');
            if (cleanPort.StartsWith("USB", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(portKind, "USB", StringComparison.OrdinalIgnoreCase))
            {
                info.Kind = StandardPortKind.Usb;
                info.KindCode = "USB";
                info.StandardizedPortName = cleanPort;
                return info;
            }

            if (NetworkAddressHelper.IsUsableIPv4(wsdIp))
            {
                info.Kind = StandardPortKind.TcpIp;
                info.KindCode = "TCPIP";
                info.HostIp = wsdIp.Trim();
                info.StandardizedPortName = info.HostIp;
                info.WasConvertedFromWsd = true;
                return info;
            }

            IDictionary<string, object> portObj;
            if (!string.IsNullOrEmpty(portName) && legacyPorts.TryGetValue(portName, out portObj))
            {
                string hostAddr = JsonSerializerHelper.GetString(portObj, "HostAddress", string.Empty);
                string ipFromHost = NetworkAddressHelper.ExtractFirstUsableIPv4(hostAddr, false);
                if (!string.IsNullOrEmpty(ipFromHost))
                {
                    info.Kind = StandardPortKind.TcpIp;
                    info.KindCode = "TCPIP";
                    info.HostIp = ipFromHost;
                    info.StandardizedPortName = cleanPort;
                    string proto = JsonSerializerHelper.GetString(portObj, "Protocol", "RAW");
                    info.Protocol = (proto == "2" || string.Equals(proto, "LPR", StringComparison.OrdinalIgnoreCase)) ? "LPR" : "RAW";
                    info.PortNumber = JsonSerializerHelper.GetInt(portObj, "PortNumber", info.Protocol == "LPR" ? 515 : 9100);
                    info.QueueName = JsonSerializerHelper.GetString(portObj, "Queue", string.Empty);
                    info.LprByteCounting = JsonSerializerHelper.GetBool(portObj, "ByteCount", false);
                    return info;
                }
            }

            string ipFromPortName = !cleanPort.StartsWith("WSD", StringComparison.OrdinalIgnoreCase)
                ? NetworkAddressHelper.ExtractFirstUsableIPv4(cleanPort, false)
                : null;
            if (!string.IsNullOrEmpty(ipFromPortName))
            {
                info.Kind = StandardPortKind.TcpIp;
                info.KindCode = "TCPIP";
                info.HostIp = ipFromPortName;
                info.StandardizedPortName = cleanPort;
                return info;
            }

            info.Kind = StandardPortKind.Unknown;
            info.KindCode = "UNKNOWN";
            info.ConversionNote = string.Format("레거시 백업 포트('{0}')를 표준 3축 포트로 변환할 수 없습니다.", portName);
            return info;
        }

        private static string ReadManifestJsonFromPackage(string path)
        {
            if (File.Exists(path))
            {
                if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    using (ZipArchive zip = ZipFile.OpenRead(path))
                    {
                        for (int i = 0; i < zip.Entries.Count; i++)
                        {
                            ZipArchiveEntry entry = zip.Entries[i];
                            if (string.Equals(entry.Name, "PrinterBackup.json", StringComparison.OrdinalIgnoreCase))
                            {
                                using (StreamReader sr = new StreamReader(entry.Open(), Encoding.UTF8, true))
                                {
                                    return sr.ReadToEnd();
                                }
                            }
                        }
                    }
                    return null;
                }
                return File.ReadAllText(path, Encoding.UTF8);
            }

            if (Directory.Exists(path))
            {
                string jsonFile = Path.Combine(path, "PrinterBackup.json");
                if (File.Exists(jsonFile))
                {
                    return File.ReadAllText(jsonFile, Encoding.UTF8);
                }
            }
            return null;
        }

        private static StandardizedPortInfo StandardizePortReadOnly(RawPrinterRecord raw, PrinterInventorySnapshot snapshot)
        {
            StandardizedPortInfo std = new StandardizedPortInfo();
            string primaryPort = ExtractPrimaryPortToken(raw.PortName);
            std.OriginalPortName = primaryPort;

            // 1) Shared printer connection (\\Host\Share) or Local UNC Port (\\IP\Share)
            string uncSource = null;
            if (raw.Name.StartsWith(@"\\", StringComparison.Ordinal))
            {
                uncSource = raw.Name;
            }
            else if (primaryPort.StartsWith(@"\\", StringComparison.Ordinal))
            {
                uncSource = primaryPort;
            }
            else if (raw.IsNetworkConnection && !string.IsNullOrWhiteSpace(raw.ServerName) && !string.IsNullOrWhiteSpace(raw.ShareName))
            {
                uncSource = string.Format(@"\\{0}\{1}", raw.ServerName.Trim().TrimStart('\\'), raw.ShareName.Trim());
            }

            if (!string.IsNullOrEmpty(uncSource))
            {
                string host;
                string share;
                if (NetworkAddressHelper.TryParseUncShare(uncSource, out host, out share))
                {
                    string resolvedHost = ResolveHostToIpIfKnown(host, snapshot.HostToIpHints);
                    std.Kind = StandardPortKind.SharedUnc;
                    std.KindCode = "SHARED_UNC";
                    std.ShareUncPath = string.Format(@"\\{0}\{1}", resolvedHost, share);
                    std.StandardizedPortName = std.ShareUncPath;
                    std.HostIp = NetworkAddressHelper.IsUsableIPv4(resolvedHost) ? resolvedHost : string.Empty;
                    std.ConversionNote = "표준 공유 프린터 포트";
                    return std;
                }
            }

            // 2) Wired USB port (USB001, USB002, USBPOS0, etc.)
            string cleanNoColon = primaryPort.TrimEnd(':');
            if (cleanNoColon.StartsWith("USB", StringComparison.OrdinalIgnoreCase))
            {
                std.Kind = StandardPortKind.Usb;
                std.KindCode = "USB";
                std.StandardizedPortName = cleanNoColon;
                std.ConversionNote = "표준 USB 직결 포트";
                return std;
            }

            // 3) Standard TCP/IP Port (Standard TCP/IP Monitor, Vendor/LPR Monitors, or direct IPv4 port name when not WSD)
            if (!cleanNoColon.StartsWith("WSD", StringComparison.OrdinalIgnoreCase))
            {
                TcpPortMetadata tcpMeta;
                if (snapshot.TcpPorts.TryGetValue(primaryPort, out tcpMeta) ||
                    snapshot.TcpPorts.TryGetValue(cleanNoColon, out tcpMeta))
                {
                    string resolvedTcpIp = ResolveHostToIpIfKnown(tcpMeta.HostAddress, snapshot.HostToIpHints);
                    string extractedTcpIp = NetworkAddressHelper.ExtractFirstUsableIPv4(resolvedTcpIp, false);
                    if (string.IsNullOrEmpty(extractedTcpIp))
                    {
                        extractedTcpIp = NetworkAddressHelper.ExtractFirstUsableIPv4(cleanNoColon, false);
                    }
                    if (!string.IsNullOrEmpty(extractedTcpIp))
                    {
                        std.Kind = StandardPortKind.TcpIp;
                        std.KindCode = "TCPIP";
                        std.HostIp = extractedTcpIp;
                        std.StandardizedPortName = cleanNoColon;
                        std.Protocol = tcpMeta.Protocol == 2 ? "LPR" : "RAW";
                        std.PortNumber = (int)tcpMeta.PortNumber;
                        std.QueueName = tcpMeta.QueueName;
                        std.LprByteCounting = tcpMeta.LprByteCounting;
                        std.SnmpEnabled = false;
                        std.ConversionNote = "표준 TCP/IP 포트";
                        return std;
                    }
                }

                string directIp = NetworkAddressHelper.ExtractFirstUsableIPv4(cleanNoColon, false);
                if (!string.IsNullOrEmpty(directIp))
                {
                    std.Kind = StandardPortKind.TcpIp;
                    std.KindCode = "TCPIP";
                    std.HostIp = directIp;
                    std.StandardizedPortName = cleanNoColon;
                    std.Protocol = "RAW";
                    std.PortNumber = 9100;
                    std.ConversionNote = "표준 TCP/IP 포트 (포트명 IP)";
                    return std;
                }
            }

            // 4) WSD (WSD-*) and other non-standard ports: convert ONLY if actual IP or \\IP\Share is extractable
            WsdPortMetadata wsdMeta;
            if (snapshot.WsdPorts.TryGetValue(primaryPort, out wsdMeta) ||
                snapshot.WsdPorts.TryGetValue(cleanNoColon, out wsdMeta))
            {
                if (!string.IsNullOrWhiteSpace(wsdMeta.ExtractedUncShare))
                {
                    string wHost;
                    string wShare;
                    if (NetworkAddressHelper.TryParseUncShare(wsdMeta.ExtractedUncShare, out wHost, out wShare))
                    {
                        string normHost = ResolveHostToIpIfKnown(wHost, snapshot.HostToIpHints);
                        std.Kind = StandardPortKind.SharedUnc;
                        std.KindCode = "SHARED_UNC";
                        std.ShareUncPath = string.Format(@"\\{0}\{1}", normHost, wShare);
                        std.StandardizedPortName = std.ShareUncPath;
                        std.HostIp = NetworkAddressHelper.IsUsableIPv4(normHost) ? normHost : string.Empty;
                        std.WasConvertedFromWsd = true;
                        std.ConversionNote = string.Format("비표준 포트({0}) -> 표준 공유 포트({1}) 자동 변환", primaryPort, std.ShareUncPath);
                        return std;
                    }
                }

                string wsdIp = !string.IsNullOrWhiteSpace(wsdMeta.ExtractedIp)
                    ? wsdMeta.ExtractedIp
                    : NetworkAddressHelper.ExtractIpFromWsdProperties(wsdMeta.RawProperties);
                if (NetworkAddressHelper.IsUsableIPv4(wsdIp))
                {
                    std.Kind = StandardPortKind.TcpIp;
                    std.KindCode = "TCPIP";
                    std.HostIp = wsdIp.Trim();
                    std.StandardizedPortName = std.HostIp;
                    std.Protocol = "RAW";
                    std.PortNumber = 9100;
                    std.WasConvertedFromWsd = true;
                    std.ConversionNote = string.Format("비표준 포트({0}) -> 표준 TCP/IP({1}) 자동 변환", primaryPort, std.HostIp);
                    return std;
                }
            }

            // Additional Read-Only Location/Comment URL fallback (e.g., IPP/WSD http://192.0.2.10/ws/)
            string locationIp = NetworkAddressHelper.ExtractFirstUsableIPv4(raw.Location, true);
            if (NetworkAddressHelper.IsUsableIPv4(locationIp))
            {
                std.Kind = StandardPortKind.TcpIp;
                std.KindCode = "TCPIP";
                std.HostIp = locationIp;
                std.StandardizedPortName = locationIp;
                std.Protocol = "RAW";
                std.PortNumber = 9100;
                std.WasConvertedFromWsd = true;
                std.ConversionNote = string.Format("비표준 포트({0}) Location URI -> 표준 TCP/IP({1}) 자동 변환", primaryPort, locationIp);
                return std;
            }

            std.Kind = StandardPortKind.Unknown;
            std.KindCode = "UNKNOWN";
            std.ConversionNote = string.Format(
                "비표준 포트('{0}')에서 실제 IP 또는 \\\\IP\\공유명 정보를 추출할 수 없어 백업에서 제외되었습니다.",
                primaryPort);
            return std;
        }

        private static string ExtractPrimaryPortToken(string portName)
        {
            if (string.IsNullOrWhiteSpace(portName))
            {
                return string.Empty;
            }
            int commaIdx = portName.IndexOf(',');
            if (commaIdx > 0)
            {
                return portName.Substring(0, commaIdx).Trim();
            }
            return portName.Trim();
        }

        private static string ResolveHostToIpIfKnown(string hostOrIp, Dictionary<string, string> hostHints)
        {
            if (string.IsNullOrWhiteSpace(hostOrIp))
            {
                return string.Empty;
            }
            string trimmed = hostOrIp.Trim();
            if (NetworkAddressHelper.IsUsableIPv4(trimmed))
            {
                return trimmed;
            }
            string hintedIp;
            if (hostHints != null && hostHints.TryGetValue(trimmed, out hintedIp) &&
                NetworkAddressHelper.IsUsableIPv4(hintedIp))
            {
                return hintedIp;
            }
            return trimmed;
        }

        private static int ComparePrinterPriority(BackedUpPrinterItem a, BackedUpPrinterItem b)
        {
            int rankCmp = a.VendorPriorityRank.CompareTo(b.VendorPriorityRank);
            if (rankCmp != 0)
            {
                return rankCmp;
            }
            if (a.Default != b.Default)
            {
                return a.Default ? -1 : 1;
            }
            return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        }

        private static void AddNote(BackupManifest manifest, string level, string target, string message)
        {
            BackupNoteItem note = new BackupNoteItem();
            note.Level = level;
            note.Target = target ?? string.Empty;
            note.Message = message ?? string.Empty;
            manifest.BackupNotes.Add(note);
        }
    }
}
