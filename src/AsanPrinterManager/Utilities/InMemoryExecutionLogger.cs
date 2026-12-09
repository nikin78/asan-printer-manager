using System;
using System.Collections.Generic;
using AsanPrinterManager.Abstractions;

namespace AsanPrinterManager.Utilities
{
    public sealed class InMemoryExecutionLogger : IExecutionLogger
    {
        private readonly object _syncRoot = new object();
        private readonly List<string> _lines = new List<string>();
        private readonly int _maxLines;

        public InMemoryExecutionLogger()
            : this(2000)
        {
        }

        public InMemoryExecutionLogger(int maxLines)
        {
            _maxLines = maxLines < 100 ? 100 : maxLines;
        }

        public void Info(string category, string message)
        {
            Append("INFO", category, message);
        }

        public void Warn(string category, string message)
        {
            Append("WARN", category, message);
        }

        public void Error(string category, string message)
        {
            Append("ERROR", category, message);
        }

        public IReadOnlyList<string> GetSnapshotLines()
        {
            lock (_syncRoot)
            {
                return new List<string>(_lines);
            }
        }

        private void Append(string level, string category, string message)
        {
            string stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            string cat = string.IsNullOrWhiteSpace(category) ? "Core" : category.Trim();
            string msg = message ?? string.Empty;
            string formatted = string.Format("[{0}] [{1}] [{2}] {3}", stamp, level, cat, msg);

            lock (_syncRoot)
            {
                if (_lines.Count >= _maxLines)
                {
                    _lines.RemoveAt(0);
                }
                _lines.Add(formatted);
            }
        }
    }
}
