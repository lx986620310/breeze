using Breeze.Models;

namespace Breeze.Hardware;

public interface IHardwareBridge : IDisposable
{
    string DisplayName { get; }
    bool IsRealHardware { get; }
    bool IsReady { get; }
    string? ErrorMessage { get; }
    IReadOnlyList<ChannelInfo> Channels { get; }
    IReadOnlyList<SensorReading> TemperatureSensors { get; }

    /// <summary>Refresh sensor readings and tachometer values.</summary>
    void Refresh();

    /// <summary>Apply a duty cycle (0–100) to a channel.</summary>
    void Apply(string channelId, double percent);

    /// <summary>Hand all channels back to motherboard/BIOS default control.</summary>
    void ReleaseAll();
}
