namespace Breeze.Models;

public enum ChannelKind
{
    Fan,
    Pump
}

/// <summary>
/// A software-controllable fan or pump header reported by the hardware backend.
/// </summary>
public sealed class ChannelInfo
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public ChannelKind Kind { get; init; }
    public string Source { get; init; } = string.Empty;
    public float MinSoftwareValue { get; init; } = 0;
    public float MaxSoftwareValue { get; init; } = 100;

    /// <summary>Last written duty cycle (0–100). Null until first write.</summary>
    public float? CurrentValue { get; set; }

    /// <summary>Measured tachometer reading in RPM, if the header supports it.</summary>
    public float? CurrentRpm { get; set; }

    public bool IsSoftwareControlled { get; set; }

    public string DisplayKind => Kind == ChannelKind.Pump ? "水泵" : "风扇";
}
