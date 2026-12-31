namespace Breeze.Models;

public enum ControlMode
{
    Quiet,
    Auto,
    Performance,
    Manual
}

public enum ThemeMode
{
    System,
    Light,
    Dark
}

public enum BackendMode
{
    Auto,
    Hardware,
    Simulation
}

public sealed class AppSettings
{
    public bool AutoControlEnabled { get; set; } = true;
    public ControlMode Mode { get; set; } = ControlMode.Auto;
    public ThemeMode Theme { get; set; } = ThemeMode.System;
    public BackendMode Backend { get; set; } = BackendMode.Auto;
    public int PollingMilliseconds { get; set; } = 1000;
    public bool StartWithWindows { get; set; }
    public string? TemperatureSourceId { get; set; }
    public FanCurve FanCurve { get; set; } = FanCurve.Balanced();
    public FanCurve PumpCurve { get; set; } = FanCurve.PumpDefault();
    public SafetyPolicy Safety { get; set; } = new();

    /// <summary>Manual duty overrides by channel id (0–100).</summary>
    public Dictionary<string, double> ManualValues { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
