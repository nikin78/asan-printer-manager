using System;
using AsanPrinterManager.Models;

namespace AsanPrinterManager.Utilities
{
    /// <summary>
    /// Strongly-typed UInt32 bitwise helper for Win32 printer attributes and REG_DWORD conversion.
    /// Safely handles high-bit values such as 0x80000800u without OverflowException.
    /// </summary>
    public static class PrinterAttributeBitwise
    {
        public const uint EnableBidiFlag = WinSpoolConstants.PrinterAttributeEnableBidi; // 0x0800u
        public const uint DisableBidiMask = ~EnableBidiFlag;                             // 0xFFFFF7FFu

        public static uint ClearEnableBidi(uint attributes)
        {
            return attributes & DisableBidiMask;
        }

        public static bool IsBidiEnabled(uint attributes)
        {
            return (attributes & EnableBidiFlag) != 0u;
        }

        public static int ToRegDwordValue(uint attributes)
        {
            return unchecked((int)attributes);
        }

        public static uint FromRegDwordValue(object rawRegistryValue)
        {
            if (rawRegistryValue == null)
            {
                return 0u;
            }
            if (rawRegistryValue is uint)
            {
                return (uint)rawRegistryValue;
            }
            if (rawRegistryValue is int)
            {
                return unchecked((uint)(int)rawRegistryValue);
            }
            if (rawRegistryValue is long)
            {
                return unchecked((uint)((long)rawRegistryValue & 0xFFFFFFFFL));
            }
            if (rawRegistryValue is ulong)
            {
                return unchecked((uint)((ulong)rawRegistryValue & 0xFFFFFFFFUL));
            }

            long parsedSigned;
            if (long.TryParse(Convert.ToString(rawRegistryValue), out parsedSigned))
            {
                return unchecked((uint)(parsedSigned & 0xFFFFFFFFL));
            }
            return 0u;
        }

        public static int ClearEnableBidiToRegDword(object currentRegistryValue)
        {
            uint current = FromRegDwordValue(currentRegistryValue);
            uint cleared = ClearEnableBidi(current);
            return ToRegDwordValue(cleared);
        }
    }
}
