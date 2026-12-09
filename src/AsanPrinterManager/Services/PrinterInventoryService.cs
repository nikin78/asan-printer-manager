using System;
using System.Collections.Generic;
using AsanPrinterManager.Abstractions;
using AsanPrinterManager.Models;

namespace AsanPrinterManager.Services
{
    /// <summary>
    /// High-speed Windows 10 / 11 Read-Only printer inventory service combining
    /// Win32 winspool.drv enumeration with direct Registry inspection and virtual printer filtering.
    /// </summary>
    public sealed class PrinterInventoryService
    {
        private readonly IReadOnlyPrinterProbe _probe;
        private readonly IExecutionLogger _logger;

        public PrinterInventoryService(IReadOnlyPrinterProbe probe, IExecutionLogger logger)
        {
            if (probe == null)
            {
                throw new ArgumentNullException("probe");
            }
            _probe = probe;
            _logger = logger;
        }

        public PrinterInventorySnapshot QueryAllRaw()
        {
            PrinterInventorySnapshot snapshot = _probe.CaptureSnapshot();
            if (_logger != null)
            {
                _logger.Info("Inventory", string.Format(
                    "Win32+Registry 듀얼 프린터 조회 완료: 총 {0}개 ({1} ms, OS={2} Build {3})",
                    snapshot.Printers.Count,
                    snapshot.ElapsedMilliseconds,
                    snapshot.OsCaption,
                    snapshot.OsBuild));
            }
            return snapshot;
        }

        public IReadOnlyList<RawPrinterRecord> QueryPhysicalPrinters(
            out PrinterInventorySnapshot fullSnapshot,
            out List<ExcludedPrinterRecord> excludedVirtuals)
        {
            fullSnapshot = QueryAllRaw();
            excludedVirtuals = new List<ExcludedPrinterRecord>();
            List<RawPrinterRecord> physical = new List<RawPrinterRecord>();

            for (int i = 0; i < fullSnapshot.Printers.Count; i++)
            {
                RawPrinterRecord rec = fullSnapshot.Printers[i];
                if (rec == null || string.IsNullOrWhiteSpace(rec.Name))
                {
                    continue;
                }

                string virtualReason;
                if (PrinterFilter.IsVirtualPrinter(rec.Name, rec.DriverName, rec.PortName, out virtualReason))
                {
                    ExcludedPrinterRecord ex = new ExcludedPrinterRecord();
                    ex.PrinterName = rec.Name;
                    ex.DriverName = rec.DriverName;
                    ex.PortName = rec.PortName;
                    ex.ReasonCode = ExclusionReasonCode.VirtualPrinterOrPort.ToString();
                    ex.ReasonDetail = virtualReason;
                    excludedVirtuals.Add(ex);
                    continue;
                }

                physical.Add(rec);
            }

            return physical;
        }
    }
}
