using System.Collections.Concurrent;
using PokeOmniverse.Core.Models;

namespace PokeOmniverse.Core.Services;

public class SystemLogger
{
    private static readonly Lazy<SystemLogger> _instance = new(() => new SystemLogger());
    public static SystemLogger Instance => _instance.Value;

    private readonly List<SystemLogEntry> _logs = new();
    private readonly object _lock = new();
    private const int MaxLogs = 1000;

    public event Action<SystemLogEntry>? LogAdded;

    public void Log(string category, string message, string level = "INFO")
    {
        var entry = new SystemLogEntry
        {
            Timestamp = DateTime.Now.ToString("HH:mm:ss"),
            Category = category,
            Level = level,
            Message = message
        };

        lock (_lock)
        {
            _logs.Add(entry);
            if (_logs.Count > MaxLogs)
            {
                _logs.RemoveAt(0);
            }
        }

        Console.WriteLine($"[{entry.Timestamp}] [{entry.Category}] [{entry.Level}] {entry.Message}");
        LogAdded?.Invoke(entry);
    }

    public void Info(string category, string message) => Log(category, message, "INFO");
    public void Success(string category, string message) => Log(category, message, "SUCCESS");
    public void Warning(string category, string message) => Log(category, message, "WARNING");
    public void Error(string category, string message) => Log(category, message, "ERROR");

    public List<SystemLogEntry> GetRecentLogs()
    {
        lock (_lock)
        {
            return new List<SystemLogEntry>(_logs);
        }
    }
}
