using System.ComponentModel;
using System.Runtime.CompilerServices;
using Breeze.Models;

namespace Breeze.ViewModels;

public sealed class ChannelViewModel : INotifyPropertyChanged
{
    private readonly ChannelInfo _info;
    private readonly AppSettings _settings;
    private readonly Action<string, double> _onManualChange;

    public ChannelViewModel(ChannelInfo info, AppSettings settings, Action<string, double> onManualChange)
    {
        _info = info;
        _settings = settings;
        _onManualChange = onManualChange;
    }

    public string Id => _info.Id;
    public string Name => _info.Name;
    public string Source => _info.Source;
    public bool IsPump => _info.Kind == ChannelKind.Pump;
    public string KindLabel => IsPump ? "水泵" : "风扇";
    public int MinDuty => (int)Math.Ceiling(_info.MinSoftwareValue);
    public bool HasHardwareFloor => !IsPump && MinDuty > 0;
    public string HardwareFloorText => HasHardwareFloor ? $"硬件最低 {MinDuty}%" : string.Empty;

    public double Duty
    {
        get => Math.Round(_info.CurrentValue ?? 0);
        set
        {
            double clamped = Math.Clamp(value, _info.MinSoftwareValue, _info.MaxSoftwareValue);
            if (IsPump)
                clamped = Math.Max(clamped, _settings.Safety.MinimumPumpPercent);

            _onManualChange(_info.Id, clamped);
            _info.CurrentValue = (float)clamped;
            _info.IsSoftwareControlled = true;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DutyText));
        }
    }

    public string DutyText => $"{Duty:0}%";
    public string RpmText => _info.CurrentRpm is { } rpm && rpm > 0 ? $"{rpm:0} RPM" : "— RPM";

    public void Refresh()
    {
        OnPropertyChanged(nameof(Duty));
        OnPropertyChanged(nameof(DutyText));
        OnPropertyChanged(nameof(RpmText));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
