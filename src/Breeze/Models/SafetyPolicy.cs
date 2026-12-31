namespace Breeze.Models;

/// <summary>
/// Guardrails that protect the PC from overheating. These limits are enforced
/// after every curve/manual calculation and cannot be bypassed from the UI.
/// </summary>
public sealed class SafetyPolicy
{
    /// <summary>Switch all fans and the pump to 100% above CriticalTemperatureC.</summary>
    public bool ThermalFailsafeEnabled { get; set; } = true;

    /// <summary>Temperature (°C) at which emergency full speed engages.</summary>
    public double CriticalTemperatureC { get; set; } = 85;

    /// <summary>Hysteresis (°C) before emergency full speed disengages.</summary>
    public double CriticalHysteresisC { get; set; } = 5;

    /// <summary>Absolute pump floor (%). Pump never runs slower than this.</summary>
    public int MinimumPumpPercent { get; set; } = 60;

    /// <summary>Temperature (°C) at which the pump is boosted regardless of curve.</summary>
    public double PumpBoostTemperatureC { get; set; } = 75;

    /// <summary>Minimum pump duty (%) once PumpBoostTemperatureC is reached.</summary>
    public int PumpBoostPercent { get; set; } = 90;

    /// <summary>If the temperature sensor stops reporting for this long, run at 100%.</summary>
    public int StaleSensorSeconds { get; set; } = 8;

    /// <summary>Maximum duty change per polling tick to avoid abrupt acoustic jumps.</summary>
    public int MaxStepPercentPerTick { get; set; } = 12;

    public int ClampPump(int percent) => Math.Max(Math.Clamp(percent, 0, 100), MinimumPumpPercent);
}
