using System;
using System.Text.RegularExpressions;

namespace AsanPrinterManager.Services
{
    /// <summary>
    /// Enforces virtual printer and virtual port blocking across BOTH backup scanning
    /// and restore manifest loading.
    /// </summary>
    public static class PrinterFilter
    {
        private static readonly Regex VirtualPrinterOrDriverRegex = new Regex(
            @"(?i)(^Microsoft\s+Print\s+to\s+PDF$|" +
            @"^Microsoft\s+XPS\s+Document\s+Writer$|" +
            @"^Microsoft\s+XPS\b|" +
            @"^(?:Microsoft\s+)?Fax$|" +
            @"^Microsoft\s+Shared\s+Fax\s+Driver$|" +
            @"\bOneNote\b|" +
            @"Send\s+To\s+OneNote|" +
            @"Hancom\s*PDF|" +
            @"한컴\s*PDF|" +
            @"Haansoft\s*PDF|" +
            @"Adobe\s*PDF|" +
            @"PDFCreator|" +
            @"\bdoPDF\b|" +
            @"CutePDF|" +
            @"Foxit.*PDF|" +
            @"Bullzip|" +
            @"PDF24|" +
            @"PrimoPDF)",
            RegexOptions.Compiled);

        private static readonly Regex VirtualPortTokenRegex = new Regex(
            @"(?i)^(?:PORTPROMPT:?|FILE:?|SHRFAX:?|NUL:?|XPSPort.*|TS\d+:?|PDF24.*|OneNote.*|Microsoft\.Office\.OneNote.*)$",
            RegexOptions.Compiled);

        private static readonly Regex VirtualLocalPipePortRegex = new Regex(
            @"(?i)^\\\\\.\\pipe\\(?:PDF|Fax|OneNote|XPS)",
            RegexOptions.Compiled);

        public static bool IsVirtualPrinter(string printerName, string driverName, string portName)
        {
            string reason;
            return IsVirtualPrinter(printerName, driverName, portName, out reason);
        }

        public static bool IsVirtualPrinter(string printerName, string driverName, string portName, out string reason)
        {
            reason = string.Empty;

            if (!string.IsNullOrWhiteSpace(printerName))
            {
                string cleanName = printerName.Trim();
                if (VirtualPrinterOrDriverRegex.IsMatch(cleanName))
                {
                    reason = string.Format("가상 프린터 이름 차단: '{0}'", cleanName);
                    return true;
                }
            }

            if (!string.IsNullOrWhiteSpace(driverName))
            {
                string cleanDriver = driverName.Trim();
                if (VirtualPrinterOrDriverRegex.IsMatch(cleanDriver))
                {
                    reason = string.Format("가상 프린터 드라이버 차단: '{0}'", cleanDriver);
                    return true;
                }
            }

            if (IsVirtualPort(portName))
            {
                reason = string.Format("가상 포트 차단: '{0}'", portName != null ? portName.Trim() : string.Empty);
                return true;
            }

            return false;
        }

        public static bool IsVirtualPort(string portName)
        {
            if (string.IsNullOrWhiteSpace(portName))
            {
                return false;
            }

            string[] tokens = portName.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < tokens.Length; i++)
            {
                string token = tokens[i].Trim();
                if (token.StartsWith(@"\\", StringComparison.Ordinal))
                {
                    if (VirtualLocalPipePortRegex.IsMatch(token))
                    {
                        continue;
                    }
                    return false;
                }
                if (!VirtualPortTokenRegex.IsMatch(token))
                {
                    return false;
                }
            }
            return true;
        }
    }
}
