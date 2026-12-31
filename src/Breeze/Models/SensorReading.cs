namespace Breeze.Models;

/// <summary>
/// A temperature sensor reading exposed by the hardware backend.
/// </summary>
public sealed class SensorReading
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string HardwareName { get; init; } = string.Empty;
    public float? Value { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public string DisplayName => string.IsNullOrWhiteSpace(HardwareName)
        ? Name
        : $"{HardwareName} · {Name}";
}
