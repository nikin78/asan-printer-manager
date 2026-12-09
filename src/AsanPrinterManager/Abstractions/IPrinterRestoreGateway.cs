using System.Collections.Generic;
using AsanPrinterManager.Models;

namespace AsanPrinterManager.Abstractions
{
    public interface ISpoolerController
    {
        bool IsSpoolerRunning();
        bool StopSpooler(int timeoutMilliseconds);
        void StartSpooler(int timeoutMilliseconds);
    }

    public sealed class ProcessRunResult
    {
        public int ExitCode { get; set; }
        public string StandardOutput { get; set; }
        public string StandardError { get; set; }

        public ProcessRunResult()
        {
            StandardOutput = string.Empty;
            StandardError = string.Empty;
        }
    }

    public interface IProcessRunner
    {
        ProcessRunResult Run(string fileName, string arguments, int timeoutMilliseconds);
        bool StartDetached(string fileName, string arguments);
    }

    public interface IPrinterRestoreGateway
    {
        IReadOnlyList<string> GetInstalledDriverNames();
        IReadOnlyList<string> GetAvailableUsbPorts();
        IReadOnlyList<string> GetAssignedPrinterPorts();
        bool PortExists(string portName);
        bool EnsureTcpIpPort(StandardizedPortInfo portInfo, out string errorMessage);
        bool EnsureSharedUncAccessAndPort(string uncPath, out string errorMessage);
        bool InstallDriverFromInf(string infPath, string driverName, out string installedDriverName, out string errorMessage);
        bool EnsurePrinterQueue(string printerName, string driverName, string portName, bool isSharedConnection, out string errorMessage);
        bool ApplyDevMode(string printerName, byte[] rawDevModeBytes, out string errorMessage);
        bool SetDefaultPrinter(string printerName);

        // Atomic registry policy operations executed while Spooler is stopped inside try/finally
        object ReadPrinterAttributesRegValue(string printerName);
        void WritePrinterAttributesRegDword(string printerName, int regDwordValue);
        void DisableTcpPortSnmpInRegistry(string portName);
    }

    public interface IExecutionLogger
    {
        void Info(string category, string message);
        void Warn(string category, string message);
        void Error(string category, string message);
        IReadOnlyList<string> GetSnapshotLines();
    }
}
