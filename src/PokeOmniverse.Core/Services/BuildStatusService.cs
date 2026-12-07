using System.Text.Json;
using System.Text.Json.Serialization;

namespace PokeOmniverse.Core.Services;

public class BuildStatus
{
    [JsonPropertyName("is_running")]
    public bool IsRunning { get; set; }

    [JsonPropertyName("percent")]
    public int Percent { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = "Idle";

    [JsonPropertyName("logs")]
    public List<string> Logs { get; set; } = new();

    [JsonPropertyName("result")]
    public object? Result { get; set; }
}

public class BuildStatusService
{
    private static readonly Lazy<BuildStatusService> _instance = new(() => new BuildStatusService());
    public static BuildStatusService Instance => _instance.Value;

    private readonly BuildStatus _current = new();
    private readonly object _lock = new();

    public void Update(bool isRunning, int percent, string status, string? logMessage = null, object? result = null)
    {
        lock (_lock)
        {
            _current.IsRunning = isRunning;
            _current.Percent = percent;
            _current.Status = status;
            if (logMessage != null)
            {
                _current.Logs.Add(logMessage);
            }
            if (result != null)
            {
                _current.Result = result;
            }
        }
    }

    public void Reset()
    {
        lock (_lock)
        {
            _current.IsRunning = false;
            _current.Percent = 0;
            _current.Status = "Idle";
            _current.Logs.Clear();
            _current.Result = null;
        }
    }

    public string GetStatusJson()
    {
        lock (_lock)
        {
            return JsonSerializer.Serialize(_current);
        }
    }
}
