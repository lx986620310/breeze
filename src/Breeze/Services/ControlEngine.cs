using System.Windows.Threading;
using Breeze.Hardware;
using Breeze.Models;

namespace Breeze.Services;

public sealed record EngineSnapshot
{
    public double? TemperatureC { get; init; }
    public string TemperatureSourceName { get; init; } = "—";
    public bool EmergencyActive { get; init; }
    public string EmergencyReason { get; init; } = string.Empty;
    public bool IsControlling { get; init; }
    public IReadOnlyList<ChannelInfo> Channels { get; init; } = Array.Empty<ChannelInfo>();
    public double? FanCurveTarget { get; init; }
}

/// <summary>
/// The thermal control loop. Reads sensors, applies curves and manual modes,
/// and enforces non-bypassable pump and thermal safety limits on every tick.
/// </summary>
public sealed class ControlEngine
{
    private readonly IHardwareBridge _bridge;
    private readonly AppSettings _settings;
    private readonly Action<EngineSnapshot> _onSnapshot;
    private DispatcherTimer? _timer;
    private bool _emergencyLatched;
    private string _emergencyReason = string.Empty;
    private DateTimeOffset _lastFreshSensorAt = DateTimeOffset.UtcNow;

    public ControlEngine(IHardwareBridge bridge, AppSettings settings, Action<EngineSnapshot> onSnapshot)
    {
        _bridge = bridge;
        _settings = settings;
        _onSnapshot = onSnapshot;
    }

    public void Start()
    {
        if (_timer is not null) return;
        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(Math.Clamp(_settings.PollingMilliseconds, 250, 10000))
        };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Tick();
    }

    public void SetPollingInterval(int milliseconds)
    {
        if (_timer is not null)
            _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(milliseconds, 250, 10000));
    }

    public void Stop()
    {
        _timer?.Stop();
        _timer = null;
        _bridge.ReleaseAll();
    }

    /// <summary>Immediately releases all channels to motherboard/BIOS control.</summary>
    public void RestoreDefaults()
    {
        _emergencyLatched = false;
        _emergencyReason = string.Empty;
        _settings.AutoControlEnabled = false;
        _bridge.ReleaseAll();
        Tick();
    }

    public void Tick()
    {
        _bridge.Refresh();

        var sensor = ResolveTemperatureSensor();
        double? temp = sensor?.Value;
        if (temp.HasValue)
            _lastFreshSensorAt = sensor!.UpdatedAt;

        bool stale = !temp.HasValue ||
                     DateTimeOffset.UtcNow - _lastFreshSensorAt > TimeSpan.FromSeconds(_settings.Safety.StaleSensorSeconds);

        var policy = _settings.Safety;
        if (stale)
        {
            _emergencyLatched = true;
            _emergencyReason = "温度传感异常 · 已全速保护";
        }
        else if (policy.ThermalFailsafeEnabled)
        {
            if (temp!.Value >= policy.CriticalTemperatureC)
            {
                _emergencyLatched = true;
                _emergencyReason = $"高温保护 · {temp.Value:0}°C ≥ {policy.CriticalTemperatureC:0}°C";
            }
            else if (_emergencyLatched && temp.Value <= policy.CriticalTemperatureC - policy.CriticalHysteresisC)
            {
                _emergencyLatched = false;
                _emergencyReason = string.Empty;
            }
        }
        else
        {
            _emergencyLatched = stale;
            _emergencyReason = stale ? "温度传感异常 · 已全速保护" : string.Empty;
        }

        bool emergency = _emergencyLatched;
        double effectiveTemp = temp ?? 90;

        if (_settings.AutoControlEnabled)
        {
            foreach (var channel in _bridge.Channels)
            {
                double target = ComputeTarget(channel, effectiveTemp, emergency);
                double current = channel.CurrentValue ?? target;

                if (emergency)
                {
                    _bridge.Apply(channel.Id, 100);
                    channel.CurrentValue = 100;
                    channel.IsSoftwareControlled = true;
                    continue;
                }

                double maxStep = Math.Max(1, policy.MaxStepPercentPerTick);
                double smoothed = current + Math.Clamp(target - current, -maxStep, maxStep);
                smoothed = Math.Clamp(smoothed, channel.MinSoftwareValue, channel.MaxSoftwareValue);

                if (Math.Abs(smoothed - current) >= 0.4 || !channel.IsSoftwareControlled)
                {
                    _bridge.Apply(channel.Id, smoothed);
                    channel.CurrentValue = (float)smoothed;
                    channel.IsSoftwareControlled = true;
                }
            }
        }

        _onSnapshot(new EngineSnapshot
        {
            TemperatureC = temp,
            TemperatureSourceName = sensor?.DisplayName ?? "未检测到温度传感器",
            EmergencyActive = emergency,
            EmergencyReason = _emergencyReason,
            IsControlling = _settings.AutoControlEnabled,
            Channels = _bridge.Channels.ToList(),
            FanCurveTarget = _settings.FanCurve.Evaluate(effectiveTemp)
        });
    }

    public double ComputeTarget(ChannelInfo channel, double temperatureC, bool emergency)
    {
        if (emergency) return 100;

        var policy = _settings.Safety;
        double baseTarget;

        if (channel.Kind == ChannelKind.Pump)
        {
            baseTarget = _settings.PumpCurve.Evaluate(temperatureC);
            baseTarget = Math.Max(baseTarget, policy.MinimumPumpPercent);
            if (temperatureC >= policy.PumpBoostTemperatureC)
                baseTarget = Math.Max(baseTarget, policy.PumpBoostPercent);
            return Math.Clamp(baseTarget, policy.MinimumPumpPercent, 100);
        }

        baseTarget = _settings.Mode switch
        {
            ControlMode.Quiet => Math.Min(_settings.FanCurve.Evaluate(temperatureC), 45),
            ControlMode.Performance => Math.Max(_settings.FanCurve.Evaluate(temperatureC), 75),
            ControlMode.Manual => _settings.ManualValues.TryGetValue(channel.Id, out double manual)
                ? manual
                : channel.CurrentValue ?? 40,
            _ => _settings.FanCurve.Evaluate(temperatureC)
        };

        return Math.Clamp(baseTarget, channel.MinSoftwareValue, channel.MaxSoftwareValue);
    }

    private SensorReading? ResolveTemperatureSensor()
    {
        var fresh = _bridge.TemperatureSensors.Where(s => s.Value.HasValue).ToList();
        if (fresh.Count == 0) return null;

        if (!string.IsNullOrWhiteSpace(_settings.TemperatureSourceId))
        {
            var selected = fresh.FirstOrDefault(s => s.Id == _settings.TemperatureSourceId);
            if (selected is not null) return selected;
        }

        return fresh.FirstOrDefault(s => s.Name.Contains("CPU 封装", StringComparison.OrdinalIgnoreCase))
            ?? fresh.FirstOrDefault(s => s.Name.Contains("CPU 最高核心", StringComparison.OrdinalIgnoreCase))
            ?? fresh.FirstOrDefault(s => s.Name == "CPU")
            ?? fresh.OrderByDescending(s => s.Value).First();
    }
}
