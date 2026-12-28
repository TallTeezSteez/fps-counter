using FpsCounter.Core;

namespace FpsCounter.App;

/// <summary>
/// PC-wide stats: GPU from the NVIDIA driver, CPU and RAM from Windows.
/// None of this looks at a game. Anything unavailable comes back null and prints as "--".
/// </summary>
internal sealed class HardwareStats : IDisposable
{
    private bool _nvmlOk;
    private IntPtr _gpu;
    private ulong _prevIdle, _prevTotal;
    private bool _havePrev;

    public HardwareStats()
    {
        try
        {
            if (NativeMethods.NvmlInit() == 0 && NativeMethods.NvmlDeviceGetHandleByIndex(0, out _gpu) == 0)
                _nvmlOk = true;
            else
                Log.Write("NVIDIA stats are not available (NVML did not start).");
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            Log.Write("NVIDIA stats are not available: " + e.Message);
        }
    }

    public HardwareSnapshot Read()
    {
        int? temp = null, load = null;
        double? vram = null;
        if (_nvmlOk)
        {
            try
            {
                if (NativeMethods.NvmlDeviceGetTemperature(_gpu, 0, out uint t) == 0) temp = (int)t;
                if (NativeMethods.NvmlDeviceGetUtilizationRates(_gpu, out var u) == 0) load = (int)u.Gpu;
                if (NativeMethods.NvmlDeviceGetMemoryInfo(_gpu, out var m) == 0) vram = m.Used / 1073741824.0;
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
            {
                _nvmlOk = false;
            }
        }

        int? cpu = null;
        if (NativeMethods.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            ulong total = kernel.Value + user.Value; // kernel time already includes idle time
            if (_havePrev && total > _prevTotal)
            {
                double busy = 1.0 - (double)(idle.Value - _prevIdle) / (total - _prevTotal);
                cpu = (int)Math.Round(Math.Clamp(busy, 0, 1) * 100);
            }
            _prevIdle = idle.Value; _prevTotal = total; _havePrev = true;
        }

        double? ram = null;
        var mem = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        if (NativeMethods.GlobalMemoryStatusEx(ref mem)) ram = (mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0;

        return new HardwareSnapshot(temp, load, cpu, vram, ram);
    }

    public void Dispose()
    {
        if (!_nvmlOk) return;
        _nvmlOk = false;
        try { NativeMethods.NvmlShutdown(); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
    }
}
