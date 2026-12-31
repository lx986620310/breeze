using System.Text.RegularExpressions;
using Breeze.Models;
using LibreHardwareMonitor.Hardware;
using ControlMode = LibreHardwareMonitor.Hardware.ControlMode;

namespace Breeze.Hardware;

/// <summary>
/// Real hardware backend based on LibreHardwareMonitorLib.
/// Supports Super I/O, Embedded Controller, and compatible USB fan controllers on Windows.
/// Requires the bundled WinRing0 kernel driver (loaded with administrator rights).
/// </summary>
public sealed class LibreHardwareBridge : IHardwareBridge
{
    private readonly Computer _computer;
    private readonly Dictionary<string, IControl> _controls = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ISensor> _fanSensors = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SensorReading> _sensors = new(StringComparer.OrdinalIgnoreCase);

    public string DisplayName => "主板硬件控制";
    public bool IsRealHardware => true;
    public bool IsReady { get; }
    public string? ErrorMessage { get; }
    public IReadOnlyList<ChannelInfo> Channels { get; private set; } = Array.Empty<ChannelInfo>();
    public IReadOnlyList<SensorReading> TemperatureSensors => _sensors.Values.OrderBy(s => s.DisplayName).ToList();

    public LibreHardwareBridge()
    {
        _computer = new Computer
        {
            IsMotherboardEnabled = true,
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsControllerEnabled = true
        };

        try
        {
            _computer.Open();
            Discover();
            if (_controls.Count == 0)
            {
                ErrorMessage = "未发现可软件调节的风扇 / 水泵接口。请以管理员身份重启 Breeze，或确认主板支持 PWM 软件控制。";
                IsReady = false;
            }
            else
            {
                IsReady = true;
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"硬件驱动初始化失败：{ex.Message}。请以管理员身份重启 Breeze 以加载 WinRing0 驱动。";
            IsReady = false;
        }
    }

    private void Discover()
    {
        foreach (var hardware in _computer.Hardware)
            Visit(hardware);

        var channels = new List<ChannelInfo>();
        var usedNames = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var (id, control) in _controls)
        {
            var associated = control.Sensor;
            string rawName = associated?.Name?.Trim() is { Length: > 0 } n ? n : "风扇通道";
            string friendly = FriendlyChannelName(rawName);
            if (usedNames.TryGetValue(friendly, out int count))
            {
                usedNames[friendly] = count + 1;
                friendly = $"{friendly} {count + 1}";
            }
            else
            {
                usedNames[friendly] = 1;
            }

            var kind = IsPump(rawName, id) ? ChannelKind.Pump : ChannelKind.Fan;
            float min = Math.Clamp(control.MinSoftwareValue, 0, 100);
            float max = Math.Clamp(control.MaxSoftwareValue > 0 ? control.MaxSoftwareValue : 100, min, 100);

            channels.Add(new ChannelInfo
            {
                Id = id,
                Name = friendly,
                Kind = kind,
                Source = associated?.Hardware?.Name ?? "主板",
                MinSoftwareValue = min,
                MaxSoftwareValue = max,
                CurrentValue = control.ControlMode == ControlMode.Software ? control.SoftwareValue : null,
                IsSoftwareControlled = control.ControlMode == ControlMode.Software
            });
        }

        Channels = channels
            .OrderByDescending(c => c.Kind == ChannelKind.Pump)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void Visit(IHardware hardware)
    {
        hardware.Update();
        string hwId = hardware.Identifier.ToString();

        foreach (var sensor in hardware.Sensors)
        {
            string sensorId = sensor.Identifier.ToString();
            if (sensor.SensorType == SensorType.Fan)
                _fanSensors[CombineKey(sensorId)] = sensor;

            if (sensor.SensorType == SensorType.Temperature && sensor.Value is { } temp && temp is > 0 and < 125)
            {
                string id = $"{hwId}|temp|{sensor.Index}|{sensor.Name}";
                _sensors[id] = new SensorReading
                {
                    Id = id,
                    Name = FriendlySensorName(sensor.Name ?? "温度", hardware.HardwareType),
                    HardwareName = hardware.Name,
                    Value = temp,
                    UpdatedAt = DateTimeOffset.UtcNow
                };
            }

            if (sensor.Control is { } control)
            {
                _controls[control.Identifier.ToString()] = control;
            }
        }

        foreach (var sub in hardware.SubHardware)
            Visit(sub);
    }

    public void Refresh()
    {
        if (!IsReady) return;

        foreach (var hardware in _computer.Hardware)
            RefreshHardware(hardware);

        foreach (var channel in Channels)
        {
            if (!_controls.TryGetValue(channel.Id, out var control)) continue;

            channel.IsSoftwareControlled = control.ControlMode == ControlMode.Software;
            if (channel.IsSoftwareControlled)
                channel.CurrentValue = control.SoftwareValue;

            channel.CurrentRpm = FindRpm(control) ?? channel.CurrentRpm;
        }
    }

    private void RefreshHardware(IHardware hardware)
    {
        hardware.Update();
        string hwId = hardware.Identifier.ToString();

        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.SensorType == SensorType.Temperature && sensor.Value is { } temp && temp is > 0 and < 125)
            {
                string id = $"{hwId}|temp|{sensor.Index}|{sensor.Name}";
                if (_sensors.TryGetValue(id, out var reading))
                {
                    reading.Value = temp;
                    reading.UpdatedAt = DateTimeOffset.UtcNow;
                }
            }
            else if (sensor.SensorType == SensorType.Fan)
            {
                _fanSensors[CombineKey(sensor.Identifier.ToString())] = sensor;
            }
        }

        foreach (var sub in hardware.SubHardware)
            RefreshHardware(sub);
    }

    private float? FindRpm(IControl control)
    {
        if (control.Sensor?.SensorType == SensorType.Fan)
            return control.Sensor.Value;

        foreach (string id in new[] { control.Identifier.ToString(), control.Sensor?.Identifier.ToString() ?? "" })
        {
            if (!string.IsNullOrEmpty(id) &&
                _fanSensors.TryGetValue(CombineKey(id.Replace("/control/", "/fan/")), out var sensor))
                return sensor.Value;
        }
        return null;
    }

    public void Apply(string channelId, double percent)
    {
        if (!IsReady || !_controls.TryGetValue(channelId, out var control)) return;

        float min = Math.Clamp(control.MinSoftwareValue, 0, 100);
        float max = Math.Clamp(control.MaxSoftwareValue > 0 ? control.MaxSoftwareValue : 100, min, 100);
        control.SetSoftware(Math.Clamp((float)percent, min, max));
    }

    public void ReleaseAll()
    {
        foreach (var control in _controls.Values)
        {
            try { control.SetDefault(); }
            catch { /* Some headers do not support restoring default mode. */ }
        }
    }

    public void Dispose()
    {
        ReleaseAll();
        _computer.Close();
    }

    private static (string HardwareId, string Last) MakeKey(string identifier)
    {
        var parts = identifier.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return (identifier, string.Empty);
        return (string.Join("/", parts.Take(parts.Length - 2)), parts[^1]);
    }

    private static string CombineKey(string identifier)
    {
        var (hwId, last) = MakeKey(identifier);
        return $"{hwId}/{last}";
    }

    private static bool IsPump(string name, string identifier)
    {
        string text = $"{name} {identifier}";
        return text.Contains("pump", StringComparison.OrdinalIgnoreCase)
            || text.Contains("aio", StringComparison.OrdinalIgnoreCase)
            || text.Contains("w_pump", StringComparison.OrdinalIgnoreCase)
            || text.Contains("water", StringComparison.OrdinalIgnoreCase);
    }

    private static string FriendlyChannelName(string raw)
    {
        if (raw.Contains("CPU_FAN", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("CPU Fan", StringComparison.OrdinalIgnoreCase))
            return "CPU 风扇";

        if (IsPump(raw, ""))
            return "AIO 水泵";

        var chassis = Regex.Match(raw, @"(?:CHA_FAN|Chassis Fan|SYS_FAN|System Fan)\s*(\d*)", RegexOptions.IgnoreCase);
        if (chassis.Success)
            return chassis.Groups[1].Length > 0 ? $"机箱风扇 {chassis.Groups[1].Value}" : "机箱风扇";

        if (raw.Contains("CPU_OPT", StringComparison.OrdinalIgnoreCase))
            return "CPU 风扇 (OPT)";

        return raw;
    }

    private static string FriendlySensorName(string raw, HardwareType type)
    {
        if (raw.Contains("Package", StringComparison.OrdinalIgnoreCase)) return "CPU 封装";
        if (raw.Contains("Core Max", StringComparison.OrdinalIgnoreCase)) return "CPU 最高核心";
        if (raw.Contains("CPU", StringComparison.OrdinalIgnoreCase)) return "CPU";
        if (raw.Contains("Motherboard", StringComparison.OrdinalIgnoreCase)) return "主板";
        if (raw.Contains("System", StringComparison.OrdinalIgnoreCase)) return "系统";
        return type == HardwareType.Cpu ? $"CPU · {raw}" : raw;
    }
}
