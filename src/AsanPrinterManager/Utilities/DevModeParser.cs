using System;
using System.Runtime.InteropServices;
using System.Text;
using AsanPrinterManager.Models;

namespace AsanPrinterManager.Utilities
{
    /// <summary>
    /// Bounds-checked Read-Only parser and builder for Win32 Unicode DEVMODEW structures.
    /// Extracts paper size, dimensions, orientation, DPI, color, duplex, and lossless raw bytes.
    /// </summary>
    public static class DevModeParser
    {
        public const uint DmOrientation = 0x00000001u;
        public const uint DmPaperSize = 0x00000002u;
        public const uint DmPaperLength = 0x00000004u;
        public const uint DmPaperWidth = 0x00000008u;
        public const uint DmCopies = 0x00000100u;
        public const uint DmPrintQuality = 0x00000400u;
        public const uint DmColor = 0x00000800u;
        public const uint DmDuplex = 0x00001000u;
        public const uint DmYResolution = 0x00002000u;
        public const uint DmFormName = 0x00010000u;

        private const int MinUnicodeDevModeBytes = 166;
        private const int StandardUnicodeDevModeSize = 220;
        private const int MaxReasonableDevModeBytes = 262144; // 256 KB safety cap

        public static byte[] CopyFromUnmanagedPointer(IntPtr pDevMode)
        {
            if (pDevMode == IntPtr.Zero)
            {
                return null;
            }
            ushort dmSize = unchecked((ushort)Marshal.ReadInt16(pDevMode, 68));
            ushort dmExtra = unchecked((ushort)Marshal.ReadInt16(pDevMode, 70));
            int total = (int)dmSize + (int)dmExtra;
            if (dmSize < 76 || total <= 0 || total > MaxReasonableDevModeBytes)
            {
                return null;
            }
            byte[] buffer = new byte[total];
            Marshal.Copy(pDevMode, buffer, 0, total);
            return buffer;
        }

        public static DevModeSummary ParseSummary(byte[] rawBytes)
        {
            DevModeSummary summary = new DevModeSummary();
            if (rawBytes == null || rawBytes.Length < 102)
            {
                return summary;
            }

            ushort dmSize = BitConverter.ToUInt16(rawBytes, 68);
            if (dmSize < 76)
            {
                return summary;
            }

            uint fields = BitConverter.ToUInt32(rawBytes, 72);
            short orientation = BitConverter.ToInt16(rawBytes, 76);
            short paperSize = BitConverter.ToInt16(rawBytes, 78);
            short paperLength = BitConverter.ToInt16(rawBytes, 80);
            short paperWidth = BitConverter.ToInt16(rawBytes, 82);
            short copies = BitConverter.ToInt16(rawBytes, 86);
            short printQuality = BitConverter.ToInt16(rawBytes, 90);
            short color = BitConverter.ToInt16(rawBytes, 92);
            short duplex = BitConverter.ToInt16(rawBytes, 94);
            short yResolution = BitConverter.ToInt16(rawBytes, 96);

            if ((fields & DmPaperSize) != 0u || paperSize > 0)
            {
                summary.PaperSizeCode = paperSize;
            }
            if ((fields & DmPaperWidth) != 0u && paperWidth > 0)
            {
                summary.PaperWidthTenthsMm = paperWidth;
            }
            if ((fields & DmPaperLength) != 0u && paperLength > 0)
            {
                summary.PaperLengthTenthsMm = paperLength;
            }
            if ((fields & DmOrientation) != 0u || orientation == 1 || orientation == 2)
            {
                if (orientation == 1)
                {
                    summary.Orientation = "Portrait";
                }
                else if (orientation == 2)
                {
                    summary.Orientation = "Landscape";
                }
            }
            if (((fields & DmCopies) != 0u || copies > 0) && copies > 0)
            {
                summary.Copies = copies;
            }
            if (printQuality > 0)
            {
                summary.DpiX = printQuality;
                summary.DpiY = yResolution > 0 ? yResolution : printQuality;
            }
            else if (yResolution > 0)
            {
                summary.DpiX = yResolution;
                summary.DpiY = yResolution;
            }

            if ((fields & DmColor) != 0u || color == 1 || color == 2)
            {
                if (color == 1)
                {
                    summary.ColorMode = "Monochrome";
                }
                else if (color == 2)
                {
                    summary.ColorMode = "Color";
                }
            }

            if ((fields & DmDuplex) != 0u || (duplex >= 1 && duplex <= 3))
            {
                if (duplex == 1)
                {
                    summary.DuplexMode = "Simplex";
                }
                else if (duplex == 2)
                {
                    summary.DuplexMode = "Vertical";
                }
                else if (duplex == 3)
                {
                    summary.DuplexMode = "Horizontal";
                }
            }

            if (rawBytes.Length >= MinUnicodeDevModeBytes)
            {
                string formName = ReadFixedUnicodeString(rawBytes, 102, 32);
                if (!string.IsNullOrWhiteSpace(formName))
                {
                    summary.PaperName = formName;
                }
            }

            if (string.IsNullOrWhiteSpace(summary.PaperName))
            {
                summary.PaperName = MapKnownPaperCode(summary.PaperSizeCode);
            }

            return summary;
        }

        public static byte[] BuildSyntheticDevModeBytes(
            string deviceName,
            string formName,
            short orientation,
            short paperSizeCode,
            short paperWidthTenthsMm,
            short paperLengthTenthsMm,
            short dpi,
            short colorMode,
            short duplexMode,
            byte[] driverExtraBytes)
        {
            int extraLen = driverExtraBytes != null ? driverExtraBytes.Length : 0;
            byte[] buf = new byte[StandardUnicodeDevModeSize + extraLen];

            WriteFixedUnicodeString(buf, 0, 32, deviceName);
            WriteUInt16(buf, 64, 0x0401);
            WriteUInt16(buf, 66, 0x0400);
            WriteUInt16(buf, 68, (ushort)StandardUnicodeDevModeSize);
            WriteUInt16(buf, 70, (ushort)extraLen);

            uint fields = DmOrientation | DmPaperSize | DmPaperWidth | DmPaperLength |
                          DmCopies | DmPrintQuality | DmColor | DmDuplex | DmYResolution | DmFormName;
            WriteUInt32(buf, 72, fields);
            WriteInt16(buf, 76, orientation);
            WriteInt16(buf, 78, paperSizeCode);
            WriteInt16(buf, 80, paperLengthTenthsMm);
            WriteInt16(buf, 82, paperWidthTenthsMm);
            WriteInt16(buf, 86, 1);
            WriteInt16(buf, 90, dpi);
            WriteInt16(buf, 92, colorMode);
            WriteInt16(buf, 94, duplexMode);
            WriteInt16(buf, 96, dpi);
            WriteFixedUnicodeString(buf, 102, 32, formName);

            if (extraLen > 0)
            {
                Buffer.BlockCopy(driverExtraBytes, 0, buf, StandardUnicodeDevModeSize, extraLen);
            }
            return buf;
        }

        private static string MapKnownPaperCode(short code)
        {
            switch (code)
            {
                case 1: return "Letter";
                case 5: return "Legal";
                case 8: return "A3";
                case 9: return "A4";
                case 11: return "A5";
                case 13: return "B5";
                case 256: return "Custom";
                default: return string.Empty;
            }
        }

        private static string ReadFixedUnicodeString(byte[] buffer, int byteOffset, int maxChars)
        {
            string raw = Encoding.Unicode.GetString(buffer, byteOffset, maxChars * 2);
            int nullIdx = raw.IndexOf('\0');
            if (nullIdx >= 0)
            {
                raw = raw.Substring(0, nullIdx);
            }
            return raw.Trim();
        }

        private static void WriteFixedUnicodeString(byte[] buffer, int byteOffset, int maxChars, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }
            string clipped = text.Length >= maxChars ? text.Substring(0, maxChars - 1) : text;
            byte[] bytes = Encoding.Unicode.GetBytes(clipped);
            Buffer.BlockCopy(bytes, 0, buffer, byteOffset, bytes.Length);
        }

        private static void WriteUInt16(byte[] buf, int offset, ushort val)
        {
            byte[] b = BitConverter.GetBytes(val);
            Buffer.BlockCopy(b, 0, buf, offset, 2);
        }

        private static void WriteInt16(byte[] buf, int offset, short val)
        {
            byte[] b = BitConverter.GetBytes(val);
            Buffer.BlockCopy(b, 0, buf, offset, 2);
        }

        private static void WriteUInt32(byte[] buf, int offset, uint val)
        {
            byte[] b = BitConverter.GetBytes(val);
            Buffer.BlockCopy(b, 0, buf, offset, 4);
        }
    }
}
