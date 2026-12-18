using System;
using System.Collections.Generic;
using System.IO;

namespace RevitMCP.Addin.Core
{
    public sealed class LogEntry
    {
        public DateTime Timestamp { get; set; }
        public string Level { get; set; } = "INFO";
        public string Message { get; set; } = string.Empty;

        public override string ToString() => $"[{Timestamp:HH:mm:ss}] [{Level}] {Message}";
    }

    /// <summary>
    /// Thread-safe in-memory ring-buffer + file activity logger for the Revit MCP Bridge.
    /// </summary>
    public static class BridgeLogger
    {
        private const int MaxEntries = 500;
        private static readonly object SyncLock = new object();
        private static readonly LinkedList<LogEntry> Entries = new LinkedList<LogEntry>();

        public static event Action<LogEntry>? OnLogAdded;

        public static string LogFilePath =>
            Path.Combine(BridgeSettings.SettingsDirectory, "logs", "bridge.log");

        public static void Info(string message) => Write("INFO", message);
        public static void Warn(string message) => Write("WARN", message);
        public static void Error(string message) => Write("ERROR", message);

        private static void Write(string level, string message)
        {
            var entry = new LogEntry
            {
                Timestamp = DateTime.Now,
                Level = level,
                Message = message
            };

            lock (SyncLock)
            {
                Entries.AddLast(entry);
                while (Entries.Count > MaxEntries)
                {
                    Entries.RemoveFirst();
                }

                try
                {
                    string? dir = Path.GetDirectoryName(LogFilePath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.AppendAllText(LogFilePath, $"{entry.Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}");
                }
                catch
                {
                    // Never crash Revit due to log file locking
                }
            }

            try
            {
                OnLogAdded?.Invoke(entry);
            }
            catch
            {
                // Ignore UI subscriber exceptions
            }
        }

        public static List<LogEntry> GetSnapshot()
        {
            lock (SyncLock)
            {
                return new List<LogEntry>(Entries);
            }
        }

        public static void Clear()
        {
            lock (SyncLock)
            {
                Entries.Clear();
            }
        }
    }
}
