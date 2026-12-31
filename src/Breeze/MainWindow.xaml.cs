using System.Windows;
using System.Windows.Controls;
using Breeze.ViewModels;

namespace Breeze;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        _vm.CurvesChanged += (_, _) => SyncCurveEditors();
        SyncCurveEditors();

        foreach (ComboBoxItem item in PollingCombo.Items)
        {
            if (int.TryParse(item.Tag?.ToString(), out int ms) && ms == _vm.PollingMilliseconds)
            {
                PollingCombo.SelectedItem = item;
                break;
            }
        }
        if (PollingCombo.SelectedIndex < 0) PollingCombo.SelectedIndex = 1;

        Closing += (_, _) => _vm.Dispose();
    }

    private void SyncCurveEditors()
    {
        FanCurveEditor.Curve = _vm.Settings.FanCurve;
        PumpCurveEditor.Curve = _vm.Settings.PumpCurve;
        PumpCurveEditor.MinimumPumpPercent = _vm.Settings.Safety.MinimumPumpPercent;
        FanCurveEditor.InvalidateVisual();
        PumpCurveEditor.InvalidateVisual();
    }

    private void CurveEditor_Changed(object? sender, System.EventArgs e)
    {
        _vm.SaveSettings();
        _vm.Tick();
        PumpCurveEditor.MinimumPumpPercent = _vm.Settings.Safety.MinimumPumpPercent;
    }

    private void Navigation_Checked(object? sender, RoutedEventArgs e)
    {
        // XAML sets IsChecked="True" before named elements are initialized.
        if (OverviewPage is null || sender is not RadioButton nav) return;
        OverviewPage.Visibility = nav == NavOverview ? Visibility.Visible : Visibility.Collapsed;
        CurvesPage.Visibility = nav == NavCurves ? Visibility.Visible : Visibility.Collapsed;
        SafetyPage.Visibility = nav == NavSafety ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = nav == NavSettings ? Visibility.Visible : Visibility.Collapsed;

        if (nav == NavCurves) SyncCurveEditors();
        if (nav == NavSafety)
            PumpCurveEditor.MinimumPumpPercent = _vm.Settings.Safety.MinimumPumpPercent;
    }

    private void CurveTab_Checked(object? sender, RoutedEventArgs e)
    {
        if (FanCurveEditor is null || PumpCurveEditor is null) return;
        bool pump = PumpCurveTab.IsChecked == true;
        FanCurveEditor.Visibility = pump ? Visibility.Collapsed : Visibility.Visible;
        PumpCurveEditor.Visibility = pump ? Visibility.Visible : Visibility.Collapsed;
    }

    private void PollingCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PollingCombo.SelectedItem is ComboBoxItem item &&
            int.TryParse(item.Tag?.ToString(), out int ms) && ms != _vm.PollingMilliseconds)
        {
            _vm.PollingMilliseconds = ms;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Minimize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
