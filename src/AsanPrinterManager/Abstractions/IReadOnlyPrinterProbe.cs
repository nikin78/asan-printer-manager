using AsanPrinterManager.Models;

namespace AsanPrinterManager.Abstractions
{
    /// <summary>
    /// Strictly Read-Only printer & OS metadata probe interface.
    /// Contains ZERO mutation methods so BackupService and PrinterInventoryService
    /// cannot stop Spooler, modify registry, alter ports/queues, or print test pages.
    /// </summary>
    public interface IReadOnlyPrinterProbe
    {
        PrinterInventorySnapshot CaptureSnapshot();
    }
}
