using Breeze.Models;

namespace Breeze.Hardware;

public static class HardwareBridgeFactory
{
    public static IHardwareBridge Create(BackendMode mode)
    {
        if (mode != BackendMode.Simulation)
        {
            var hardware = new LibreHardwareBridge();
            if (hardware.IsReady)
                return hardware;

            string? notice = hardware.ErrorMessage;
            hardware.Dispose();
            if (mode == BackendMode.Hardware)
                return new SimulationBridge($"真实硬件不可用：{notice}");
            return new SimulationBridge(notice);
        }

        return new SimulationBridge("当前处于演示模式，不会改动硬件。可切换至自动检测以控制真实风扇与水泵。");
    }
}
