namespace PokeOmniverse.App.Services;

public static class DevModeService
{
    private static bool _isDevMode = false;

    public static event Action<bool>? DevModeChanged;

    public static bool IsDevMode
    {
        get => _isDevMode;
        set
        {
            if (_isDevMode != value)
            {
                _isDevMode = value;
                DevModeChanged?.Invoke(_isDevMode);
            }
        }
    }

    public static void Toggle()
    {
        IsDevMode = !IsDevMode;
    }
}
