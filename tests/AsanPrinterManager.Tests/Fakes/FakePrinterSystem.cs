using System;
using System.Collections.Generic;
using AsanPrinterManager.Abstractions;
using AsanPrinterManager.Models;
using AsanPrinterManager.Services;

namespace AsanPrinterManager.Tests.Fakes
{
    public sealed class FakeBackupStorageService : IBackupStorageService
    {
        public ServerProbeResult NextServerProbe { get; set; }
        public List<BackupPackageCandidate> Candidates { get; private set; }
        public List<QuickLocalRootOption> QuickRoots { get; private set; }

        public FakeBackupStorageService()
        {
            NextServerProbe = new ServerProbeResult();
            NextServerProbe.State = NetworkConnectionState.IntranetDisconnected;
            NextServerProbe.StatusText = "사내망 미연결";
            Candidates = new List<BackupPackageCandidate>();
            QuickRoots = new List<QuickLocalRootOption>();

            QuickLocalRootOption optDesktop = new QuickLocalRootOption();
            optDesktop.Key = "DESKTOP";
            optDesktop.Label = "바탕화면";
            optDesktop.RootPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            optDesktop.IsAvailable = true;
            QuickRoots.Add(optDesktop);

            QuickLocalRootOption optC = new QuickLocalRootOption();
            optC.Key = "C";
            optC.Label = @"C:\";
            optC.RootPath = @"C:\";
            optC.IsAvailable = true;
            QuickRoots.Add(optC);

            QuickLocalRootOption optD = new QuickLocalRootOption();
            optD.Key = "D";
            optD.Label = @"D:\";
            optD.RootPath = @"D:\";
            optD.IsAvailable = false;
            QuickRoots.Add(optD);
        }

        public ServerProbeResult ProbeServerStatus(string localPrimaryIp)
        {
            return NextServerProbe;
        }

        public IReadOnlyList<BackupPackageCandidate> DiscoverBackupPackages(
            string activeServerBackupRoot,
            string currentComputerName,
            string currentIp,
            IEnumerable<string> extraLocalRoots)
        {
            return Candidates;
        }

        public IReadOnlyList<QuickLocalRootOption> GetQuickLocalRoots()
        {
            return QuickRoots;
        }
    }
    /// <summary>
    /// In-memory fake & spy implementation for unit testing with zero real OS/Spooler/Registry side effects.
    /// Tracks every read call and every mutation call so Strict Read-Only backup guarantees are verified.
    /// </summary>
    public sealed class FakePrinterSystem :
        IReadOnlyPrinterProbe,
        IPrinterRestoreGateway,
        ISpoolerController,
        IProcessRunner
    {
        public PrinterInventorySnapshot NextSnapshot { get; set; }
        public Func<int, PrinterInventorySnapshot> SnapshotFactoryByCallIndex { get; set; }

        public int CaptureSnapshotCallCount { get; private set; }
        public int MutationCallCount { get; private set; }
        public int StopSpoolerCallCount { get; private set; }
        public int StartSpoolerCallCount { get; private set; }
        public int ProcessRunCallCount { get; private set; }
        public int ProcessStartDetachedCallCount { get; private set; }

        public bool SpoolerRunningState { get; set; }
        public bool FailToStopSpooler { get; set; }
        public bool ThrowOnWriteAttributes { get; set; }
        public bool ThrowOnDisableSnmp { get; set; }

        public List<string> InstalledDrivers { get; private set; }
        public List<string> AvailableUsbPorts { get; private set; }
        public List<string> AssignedPorts { get; private set; }
        public HashSet<string> ExistingPorts { get; private set; }
        public Dictionary<string, string> CreatedQueuesPortMap { get; private set; }
        public Dictionary<string, string> CreatedQueuesDriverMap { get; private set; }
        public Dictionary<string, byte[]> AppliedDevModes { get; private set; }
        public Dictionary<string, object> RegistryPrinterAttributes { get; private set; }
        public HashSet<string> SnmpDisabledPorts { get; private set; }
        public List<string> ExecutedCommands { get; private set; }
        public string CurrentDefaultPrinter { get; private set; }

        public FakePrinterSystem()
        {
            NextSnapshot = new PrinterInventorySnapshot();
            SpoolerRunningState = true;
            InstalledDrivers = new List<string>();
            AvailableUsbPorts = new List<string>();
            AssignedPorts = new List<string>();
            ExistingPorts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            CreatedQueuesPortMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            CreatedQueuesDriverMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            AppliedDevModes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            RegistryPrinterAttributes = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            SnmpDisabledPorts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ExecutedCommands = new List<string>();
            CurrentDefaultPrinter = string.Empty;
        }

        public PrinterInventorySnapshot CaptureSnapshot()
        {
            CaptureSnapshotCallCount++;
            if (SnapshotFactoryByCallIndex != null)
            {
                return SnapshotFactoryByCallIndex(CaptureSnapshotCallCount);
            }
            return NextSnapshot;
        }

        public bool IsSpoolerRunning()
        {
            return SpoolerRunningState;
        }

        public bool StopSpooler(int timeoutMilliseconds)
        {
            MutationCallCount++;
            StopSpoolerCallCount++;
            if (FailToStopSpooler)
            {
                return false;
            }
            SpoolerRunningState = false;
            return true;
        }

        public void StartSpooler(int timeoutMilliseconds)
        {
            MutationCallCount++;
            StartSpoolerCallCount++;
            SpoolerRunningState = true;
        }

        public ProcessRunResult Run(string fileName, string arguments, int timeoutMilliseconds)
        {
            ProcessRunCallCount++;
            ExecutedCommands.Add(string.Format("{0} {1}", fileName, arguments));
            ProcessRunResult res = new ProcessRunResult();
            res.ExitCode = 0;
            return res;
        }

        public bool StartDetached(string fileName, string arguments)
        {
            ProcessStartDetachedCallCount++;
            ExecutedCommands.Add(string.Format("DETACHED: {0} {1}", fileName, arguments));
            return true;
        }

        public IReadOnlyList<string> GetInstalledDriverNames()
        {
            return InstalledDrivers;
        }

        public IReadOnlyList<string> GetAvailableUsbPorts()
        {
            return AvailableUsbPorts;
        }

        public IReadOnlyList<string> GetAssignedPrinterPorts()
        {
            return AssignedPorts;
        }

        public bool PortExists(string portName)
        {
            return ExistingPorts.Contains(portName ?? string.Empty);
        }

        public bool EnsureTcpIpPort(StandardizedPortInfo portInfo, out string errorMessage)
        {
            MutationCallCount++;
            errorMessage = string.Empty;
            string name = !string.IsNullOrWhiteSpace(portInfo.StandardizedPortName)
                ? portInfo.StandardizedPortName
                : portInfo.HostIp;
            ExistingPorts.Add(name);
            return true;
        }

        public bool EnsureSharedUncAccessAndPort(string uncPath, out string errorMessage)
        {
            MutationCallCount++;
            errorMessage = string.Empty;
            ExistingPorts.Add(uncPath);
            return true;
        }

        public bool InstallDriverFromInf(string infPath, string driverName, out string installedDriverName, out string errorMessage)
        {
            MutationCallCount++;
            errorMessage = string.Empty;
            installedDriverName = driverName;
            if (!InstalledDrivers.Contains(driverName))
            {
                InstalledDrivers.Add(driverName);
            }
            return true;
        }

        public bool EnsurePrinterQueue(string printerName, string driverName, string portName, bool isSharedConnection, out string errorMessage)
        {
            MutationCallCount++;
            errorMessage = string.Empty;
            CreatedQueuesPortMap[printerName] = portName;
            CreatedQueuesDriverMap[printerName] = driverName;
            if (!RegistryPrinterAttributes.ContainsKey(printerName))
            {
                // Simulate newly created Windows queue having PRINTER_ATTRIBUTE_LOCAL | PRINTER_ATTRIBUTE_ENABLE_BIDI
                RegistryPrinterAttributes[printerName] = unchecked((int)(0x00000040u | 0x00000800u));
            }
            return true;
        }

        public bool ApplyDevMode(string printerName, byte[] rawDevModeBytes, out string errorMessage)
        {
            MutationCallCount++;
            errorMessage = string.Empty;
            AppliedDevModes[printerName] = rawDevModeBytes;
            return true;
        }

        public bool SetDefaultPrinter(string printerName)
        {
            MutationCallCount++;
            CurrentDefaultPrinter = printerName;
            return true;
        }

        public object ReadPrinterAttributesRegValue(string printerName)
        {
            object val;
            if (RegistryPrinterAttributes.TryGetValue(printerName, out val))
            {
                return val;
            }
            return null;
        }

        public void WritePrinterAttributesRegDword(string printerName, int regDwordValue)
        {
            MutationCallCount++;
            if (ThrowOnWriteAttributes)
            {
                throw new InvalidOperationException("Simulated Registry write permission failure while Spooler is stopped.");
            }
            RegistryPrinterAttributes[printerName] = regDwordValue;
        }

        public void DisableTcpPortSnmpInRegistry(string portName)
        {
            MutationCallCount++;
            if (ThrowOnDisableSnmp)
            {
                throw new InvalidOperationException("Simulated SNMP Registry failure while Spooler is stopped.");
            }
            SnmpDisabledPorts.Add(portName);
        }
    }
}
