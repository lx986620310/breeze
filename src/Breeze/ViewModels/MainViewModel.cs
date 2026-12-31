using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using Breeze.Hardware;
using Breeze.Models;
using Breeze.Services;
using ThemeMode = Breeze.Models.ThemeMode;

namespace Breeze.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly AppSettings _settings;
    private IHardwareBridge _bridge;
    private ControlEngine _engine;

    public ObservableCollection<ChannelViewModel> Channels { get; } = new();
    public ObservableCollection<SensorReading> TemperatureSensors { get; } = new();
    public ObservableCollection<double> TemperatureHistory { get; } = new();

    public AppSettings Settings => _settings;

    private double? _temperatureC;
    public double? TemperatureC
    {
        get => _temperatureC;
        private set { _temperatureC = value; OnPropertyChanged(); OnPropertyChanged(nameof(TemperatureText)); }
    }

    public string TemperatureText => TemperatureC is { } t ? $"{t:0}" : "—";

    private string _temperatureSourceName = "—";
    public string TemperatureSourceName
    {
        get => _temperatureSourceName;
        private set { _temperatureSourceName = value; OnPropertyChanged(); }
    }

    private bool _emergencyActive;
    public bool EmergencyActive
    {
        get => _emergencyActive;
        private set { _emergencyActive = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusTitle)); OnPropertyChanged(nameof(StatusSubtitle)); }
    }

    private string _emergencyReason = string.Empty;
    public string EmergencyReason
    {
        get => _emergencyReason;
        private set { _emergencyReason = value; OnPropertyChanged(); }
    }

    public string StatusTitle => EmergencyActive ? "安全保护已启动" : TemperatureC switch
    {
        null => "等待传感器",
        >= 80 => "温度偏高",
        >= 65 => "负载适中",
        _ => "运行平稳"
    };

    public string StatusSubtitle => EmergencyActive
        ? (string.IsNullOrEmpty(EmergencyReason) ? "风扇与水泵已全速运行" : EmergencyReason)
        : IsControlling ? "自动控制中 · 安静而从容" : "自动控制已暂停";

    private bool _isControlling = true;
    public bool IsControlling
    {
        get => _isControlling;
        set
        {
            bool changed = _isControlling != value;
            _isControlling = value;
            _settings.AutoControlEnabled = value;
            if (!changed) return;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StatusSubtitle));
            SettingsStore.Save(_settings);
            _engine.Tick();
        }
    }

    public bool IsRealHardware => _bridge.IsRealHardware;
    public string HardwareDisplayName => _bridge.DisplayName;
    public string? HardwareNotice => _bridge.ErrorMessage;
    public bool NeedsElevation => !IsRealHardware && !IsAdministrator();

    /// <summary>
    /// Shows a friendly hint when WinRing0 has not unlocked motherboard fan/pump headers.
    /// </summary>
    public bool SuggestElevation => IsRealHardware && !IsAdministrator() && !Channels.Any(c => c.IsPump);

    public bool ShowHardwareHint => HardwareNotice is not null || SuggestElevation;

    public string HardwareHintText => HardwareNotice
        ?? "当前仅识别到部分风扇（如显卡风扇）。以管理员身份重启可加载主板驱动，解锁 CPU / 机箱风扇与 AIO 水泵接口。";

    private ControlMode _currentMode;
    public ControlMode CurrentMode
    {
        get => _currentMode;
        set
        {
            _currentMode = value;
            _settings.Mode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsQuietMode));
            OnPropertyChanged(nameof(IsAutoMode));
            OnPropertyChanged(nameof(IsPerformanceMode));
            OnPropertyChanged(nameof(IsManualMode));
            SettingsStore.Save(_settings);
            _engine.Tick();
        }
    }

    public bool IsQuietMode => CurrentMode == ControlMode.Quiet;
    public bool IsAutoMode => CurrentMode == ControlMode.Auto;
    public bool IsPerformanceMode => CurrentMode == ControlMode.Performance;
    public bool IsManualMode => CurrentMode == ControlMode.Manual;

    private ThemeMode _currentTheme;
    public ThemeMode CurrentTheme
    {
        get => _currentTheme;
        set
        {
            _currentTheme = value;
            _settings.Theme = value;
            App.ApplyTheme(value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsThemeSystem));
            OnPropertyChanged(nameof(IsThemeLight));
            OnPropertyChanged(nameof(IsThemeDark));
            SettingsStore.Save(_settings);
        }
    }

    public bool IsThemeSystem => CurrentTheme == ThemeMode.System;
    public bool IsThemeLight => CurrentTheme == ThemeMode.Light;
    public bool IsThemeDark => CurrentTheme == ThemeMode.Dark;

    private BackendMode _currentBackend;
    public BackendMode CurrentBackend
    {
        get => _currentBackend;
        set
        {
            _currentBackend = value;
            _settings.Backend = value;
            RebuildBackend(value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsBackendAuto));
            OnPropertyChanged(nameof(IsBackendHardware));
            OnPropertyChanged(nameof(IsBackendSimulation));
            SettingsStore.Save(_settings);
        }
    }

    public bool IsBackendAuto => CurrentBackend == BackendMode.Auto;
    public bool IsBackendHardware => CurrentBackend == BackendMode.Hardware;
    public bool IsBackendSimulation => CurrentBackend == BackendMode.Simulation;

    public SensorReading? SelectedTemperatureSensor
    {
        get => TemperatureSensors.FirstOrDefault(s => s.Id == _settings.TemperatureSourceId);
        set
        {
            _settings.TemperatureSourceId = value?.Id;
            SettingsStore.Save(_settings);
            OnPropertyChanged();
            _engine.Tick();
        }
    }

    public bool ThermalFailsafeEnabled
    {
        get => _settings.Safety.ThermalFailsafeEnabled;
        set { _settings.Safety.ThermalFailsafeEnabled = value; SettingsStore.Save(_settings); _engine.Tick(); OnPropertyChanged(); }
    }

    public double CriticalTemperatureC
    {
        get => _settings.Safety.CriticalTemperatureC;
        set { _settings.Safety.CriticalTemperatureC = Math.Clamp(value, 70, 95); SettingsStore.Save(_settings); OnPropertyChanged(); }
    }

    public int MinimumPumpPercent
    {
        get => _settings.Safety.MinimumPumpPercent;
        set
        {
            _settings.Safety.MinimumPumpPercent = (int)Math.Clamp(value, 30, 100);
            SettingsStore.Save(_settings);
            OnPropertyChanged();
            _engine.Tick();
        }
    }

    public int PollingMilliseconds
    {
        get => _settings.PollingMilliseconds;
        set
        {
            _settings.PollingMilliseconds = Math.Clamp(value, 250, 10000);
            _engine.SetPollingInterval(_settings.PollingMilliseconds);
            SettingsStore.Save(_settings);
            OnPropertyChanged();
        }
    }

    public bool StartWithWindows
    {
        get => StartupHelper.IsEnabled();
        set { StartupHelper.SetEnabled(value); _settings.StartWithWindows = value; SettingsStore.Save(_settings); OnPropertyChanged(); }
    }

    public ICommand SetModeCommand { get; }
    public ICommand SetThemeCommand { get; }
    public ICommand SetBackendCommand { get; }
    public ICommand RestoreDefaultsCommand { get; }
    public ICommand RestartAsAdminCommand { get; }
    public ICommand RedetectHardwareCommand { get; }
    public ICommand SetPresetCommand { get; }
    public ICommand OpenGitHubCommand { get; }

    public MainViewModel()
    {
        _settings = SettingsStore.Load();
        _currentMode = _settings.Mode;
        _currentTheme = _settings.Theme;
        _currentBackend = _settings.Backend;

        _bridge = HardwareBridgeFactory.Create(_settings.Backend);
        _engine = new ControlEngine(_bridge, _settings, OnSnapshot);
        PopulateChannels();

        SetModeCommand = new RelayCommand(p => { if (p is ControlMode m) CurrentMode = m; });
        SetThemeCommand = new RelayCommand(p => { if (p is ThemeMode t) CurrentTheme = t; });
        SetBackendCommand = new RelayCommand(p => { if (p is BackendMode b) CurrentBackend = b; });
        RestoreDefaultsCommand = new RelayCommand(() => _engine.RestoreDefaults());
        RedetectHardwareCommand = new RelayCommand(() => RebuildBackend(CurrentBackend));
        RestartAsAdminCommand = new RelayCommand(RestartAsAdmin);
        SetPresetCommand = new RelayCommand(ApplyPreset);
        OpenGitHubCommand = new RelayCommand(() =>
            Process.Start(new ProcessStartInfo("https://github.com/lx986620310/breeze") { UseShellExecute = true }));

        App.ApplyTheme(CurrentTheme);
        _engine.Start();
    }

    public void Tick() => _engine.Tick();

    public void SaveSettings() => SettingsStore.Save(_settings);

    private void PopulateChannels()
    {
        Channels.Clear();
        foreach (var channel in _bridge.Channels)
        {
            Channels.Add(new ChannelViewModel(channel, _settings, OnManualChannelChanged));
        }

        TemperatureSensors.Clear();
        foreach (var sensor in _bridge.TemperatureSensors)
            TemperatureSensors.Add(sensor);

        OnPropertyChanged(nameof(IsRealHardware));
        OnPropertyChanged(nameof(HardwareDisplayName));
        OnPropertyChanged(nameof(HardwareNotice));
        OnPropertyChanged(nameof(NeedsElevation));
        OnPropertyChanged(nameof(SuggestElevation));
        OnPropertyChanged(nameof(ShowHardwareHint));
        OnPropertyChanged(nameof(HardwareHintText));
        OnPropertyChanged(nameof(SelectedTemperatureSensor));
    }

    private void RebuildBackend(BackendMode mode)
    {
        _engine.Stop();
        _bridge.Dispose();
        _bridge = HardwareBridgeFactory.Create(mode);
        _engine = new ControlEngine(_bridge, _settings, OnSnapshot);
        PopulateChannels();
        _engine.Start();
    }

    private void OnManualChannelChanged(string id, double value)
    {
        foreach (var vm in Channels)
            _settings.ManualValues[vm.Id] = vm.Duty;
        _settings.ManualValues[id] = value;
        _settings.Mode = ControlMode.Manual;
        _currentMode = ControlMode.Manual;
        _settings.AutoControlEnabled = true;
        _isControlling = true;
        OnPropertyChanged(nameof(CurrentMode));
        OnPropertyChanged(nameof(IsManualMode));
        OnPropertyChanged(nameof(IsAutoMode));
        OnPropertyChanged(nameof(IsQuietMode));
        OnPropertyChanged(nameof(IsPerformanceMode));
        OnPropertyChanged(nameof(IsControlling));
        SettingsStore.Save(_settings);
        _engine.Tick();
    }

    private void ApplyPreset(object? parameter)
    {
        string preset = parameter as string ?? "balanced";
        _settings.FanCurve = preset switch
        {
            "quiet" => FanCurve.Quiet(),
            "performance" => FanCurve.Performance(),
            _ => FanCurve.Balanced()
        };
        _settings.Mode = preset switch
        {
            "quiet" => ControlMode.Quiet,
            "performance" => ControlMode.Performance,
            _ => ControlMode.Auto
        };
        _currentMode = _settings.Mode;
        OnPropertyChanged(nameof(CurrentMode));
        OnPropertyChanged(nameof(IsQuietMode));
        OnPropertyChanged(nameof(IsAutoMode));
        OnPropertyChanged(nameof(IsPerformanceMode));
        OnPropertyChanged(nameof(IsManualMode));
        SettingsStore.Save(_settings);
        CurvesChanged?.Invoke(this, EventArgs.Empty);
        _engine.Tick();
    }

    public event EventHandler? CurvesChanged;

    private void OnSnapshot(EngineSnapshot snapshot)
    {
        TemperatureC = snapshot.TemperatureC;
        TemperatureSourceName = snapshot.TemperatureSourceName;
        EmergencyActive = snapshot.EmergencyActive;
        EmergencyReason = snapshot.EmergencyReason;
        IsControlling = snapshot.IsControlling;

        foreach (var vm in Channels)
            vm.Refresh();

        if (snapshot.TemperatureC is { } t)
        {
            TemperatureHistory.Add(t);
            while (TemperatureHistory.Count > 48) TemperatureHistory.RemoveAt(0);
        }
    }

    private static void RestartAsAdmin()
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe)) return;

        string args = string.Empty;
        string hostName = Path.GetFileName(exe);
        if (hostName.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase) ||
            hostName.Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            // Running via the dotnet host: the elevated restart must include the app DLL.
            string dll = Path.Combine(AppContext.BaseDirectory, "Breeze.dll");
            if (!File.Exists(dll)) return;
            args = $"\"{dll}\"";
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args,
                UseShellExecute = true,
                Verb = "runas"
            });
            Application.Current.Shutdown();
        }
        catch (Win32Exception)
        {
            // User cancelled the UAC prompt.
        }
    }

    private static bool IsAdministrator()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    public void Dispose()
    {
        _engine.Stop();
        _bridge.Dispose();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
