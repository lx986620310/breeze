using Breeze.Hardware;
using Breeze.Models;
using Breeze.Services;

static void Assert(bool condition, string message)
{
    if (!condition) throw new Exception("FAILED: " + message);
    Console.WriteLine("  ok  " + message);
}

Console.WriteLine("Breeze self-check");

// 1. Curve interpolation
var curve = FanCurve.Balanced();
Assert(Math.Abs(curve.Evaluate(30) - 25) < 0.01, "curve lower bound");
Assert(Math.Abs(curve.Evaluate(60) - 52) < 0.01, "curve midpoint interpolation");
Assert(Math.Abs(curve.Evaluate(90) - 100) < 0.01, "curve upper bound");
Assert(Math.Abs(curve.Evaluate(10) - 25) < 0.01, "curve clamps below minimum");

// 2. Point dragging preserves monotonic temperatures
int idx = curve.MovePoint(2, 44, 80);
Assert(curve.Points[idx].TemperatureC > curve.Points[1].TemperatureC, "curve point respects lower neighbour");
Assert(curve.Points[idx].TemperatureC < curve.Points[3].TemperatureC, "curve point respects upper neighbour");

// 3. Safety policy + control engine with the simulation backend
using var bridge = new SimulationBridge();
var settings = new AppSettings
{
    AutoControlEnabled = true,
    Mode = ControlMode.Auto,
    Safety = new SafetyPolicy
    {
        MinimumPumpPercent = 60,
        CriticalTemperatureC = 85,
        ThermalFailsafeEnabled = true
    }
};

EngineSnapshot? last = null;
var engine = new ControlEngine(bridge, settings, s => last = s);

for (int i = 0; i < 30; i++) engine.Tick();

Assert(last is not null && last.TemperatureC is > 30 and < 100, "simulation reports plausible temperature");
Assert(bridge.Channels.First(c => c.Kind == ChannelKind.Pump).CurrentValue >= 60,
    "pump never drops below the safety floor");

// Manual mode must still respect the pump floor
settings.Mode = ControlMode.Manual;
foreach (var channel in bridge.Channels) settings.ManualValues[channel.Id] = 0;
engine.Tick();
Assert(bridge.Channels.First(c => c.Kind == ChannelKind.Pump).CurrentValue >= 60,
    "pump floor overrides manual zero");

// Thermal failsafe forces emergency full speed
settings.Safety.CriticalTemperatureC = 30;
engine.Tick();
Assert(last!.EmergencyActive, "critical temperature activates emergency protection");
Assert(bridge.Channels.All(c => c.CurrentValue >= 99.9), "emergency protection runs every channel at 100%");

// Hysteresis releases emergency once temperature drops well below threshold
settings.Safety.CriticalTemperatureC = 95;
for (int i = 0; i < 10; i++) engine.Tick();
Assert(!last!.EmergencyActive, "hysteresis releases emergency protection");

// Release control
engine.RestoreDefaults();
Assert(!settings.AutoControlEnabled, "restore defaults disables software control");

Console.WriteLine("ALL CHECKS PASSED");
