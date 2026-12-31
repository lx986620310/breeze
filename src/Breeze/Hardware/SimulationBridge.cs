using Breeze.Models;

namespace Breeze.Hardware;

/// <summary>
/// Safe, hardware-free demo backend. Models a realistic CPU thermal loop so the UI,
/// curves and safety policies can be explored without a WinRing0 driver.
/// </summary>
public sealed class SimulationBridge : IHardwareBridge
{
    private readonly Dictionary<string, ChannelInfo> _channels = new(StringComparer.OrdinalIgnoreCase);
    private readonly SensorReading _cpuSensor;
    private double _temperature = 46;
    private readonly Random _random = new();

    public string DisplayName => "演示模式（无硬件控制）";
    public bool IsRealHardware => false;
    public bool IsReady => true;
    public string? ErrorMessage { get; }
    public IReadOnlyList<ChannelInfo> Channels => _channels.Values.ToList();
    public IReadOnlyList<SensorReading> TemperatureSensors => new[] { _cpuSensor };

    public SimulationBridge(string? notice = null)
    {
        ErrorMessage = notice;
        _cpuSensor = new SensorReading
        {
            Id = "sim/cpu/package",
            Name = "CPU 封装",
            HardwareName = "模拟主机",
            Value = (float)_temperature
        };

        Add("sim/cpu/fan", "CPU 风扇", ChannelKind.Fan, "模拟 Super I/O");
        Add("sim/aio/pump", "AIO 水泵", ChannelKind.Pump, "模拟水泵接头");
        Add("sim/chassis/front", "机箱风扇 1", ChannelKind.Fan, "模拟 Super I/O");
        Add("sim/chassis/rear", "机箱风扇 2", ChannelKind.Fan, "模拟 Super I/O");
    }

    private void Add(string id, string name, ChannelKind kind, string source)
    {
        _channels[id] = new ChannelInfo
        {
            Id = id,
            Name = name,
            Kind = kind,
            Source = source,
            CurrentValue = kind == ChannelKind.Pump ? 65 : 40,
            CurrentRpm = kind == ChannelKind.Pump ? 1800 : 1100,
            IsSoftwareControlled = true
        };
    }

    public void Refresh()
    {
        // Cooling capacity depends on the duty cycle of all channels.
        double cooling = _channels.Values.Average(c => (c.CurrentValue ?? 50) / 100.0);
        double load = 52 + Math.Sin(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 27.0) * 14;
        double equilibrium = 30 + load * (1.15 - cooling * 0.62);
        _temperature += (equilibrium - _temperature) * 0.18 + (_random.NextDouble() - 0.5) * 0.35;
        _temperature = Math.Clamp(_temperature, 34, 96);

        _cpuSensor.Value = (float)Math.Round(_temperature, 1);
        _cpuSensor.UpdatedAt = DateTimeOffset.UtcNow;

        foreach (var channel in _channels.Values)
        {
            float duty = (float)(channel.CurrentValue ?? 50);
            float maxRpm = channel.Kind == ChannelKind.Pump ? 2800 : 1800;
            channel.CurrentRpm = (float)Math.Round(duty / 100.0 * maxRpm * (0.97 + _random.NextDouble() * 0.06));
        }
    }

    public void Apply(string channelId, double percent)
    {
        if (_channels.TryGetValue(channelId, out var channel))
        {
            channel.CurrentValue = (float)Math.Clamp(percent, 0, 100);
            channel.IsSoftwareControlled = true;
        }
    }

    public void ReleaseAll()
    {
        foreach (var channel in _channels.Values)
        {
            channel.CurrentValue = channel.Kind == ChannelKind.Pump ? 65 : 40;
            channel.IsSoftwareControlled = false;
        }
    }

    public void Dispose() { }
}
