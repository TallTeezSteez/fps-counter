using System.Diagnostics;
using System.Runtime.InteropServices;
using FpsCounter.Core;

namespace FpsCounter.App;

// PresentMon console application, pinned to 2.6.0 (tools/PresentMon.exe).
// Flags used (check against that version's README-ConsoleApplication.md when updating):
//   --process_id <pid>        watch only this one process
//   --output_stdout           write CSV rows to stdout instead of a file
//   --no_console_stats        no live table on the console
//   --session_name <name>     name of the Windows trace session, so we can stop exactly ours
//   --stop_existing_session   take over a left-behind session with the same name
//   --terminate_on_proc_exit  quit when the watched process exits
//
// PresentMon reads Windows' own frame record (ETW). It does not touch the game.

/// <summary>
/// Runs PresentMon as a hidden child process for ONE process id and feeds its output to a FrameFeed.
/// Stop() always leaves no PresentMon process and no trace session behind.
/// </summary>
internal sealed class PresentMonRunner : IDisposable
{
    public const string SessionName = "FpsCounter";

    private readonly string _exePath;
    private readonly FrameFeed _feed;
    private readonly RestartGate _gate = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly object _lock = new();
    private readonly IntPtr _job;

    private Process? _process;
    private int? _pid;
    private bool _sessionMayExist;
    private long _lastLineTicks;

    public string? LastError { get; private set; }
    public bool IsRunning { get { lock (_lock) return _process is { HasExited: false }; } }

    /// <summary>Seconds since PresentMon last gave us a line. Large when it never has.</summary>
    public double SecondsSinceLastLine
    {
        get
        {
            long t = Interlocked.Read(ref _lastLineTicks);
            return t == 0 ? double.MaxValue : (_clock.ElapsedTicks - t) / (double)Stopwatch.Frequency;
        }
    }

    public PresentMonRunner(FrameFeed feed, string? exePath = null)
    {
        _feed = feed;
        _exePath = exePath ?? Path.Combine(AppContext.BaseDirectory, "tools", "PresentMon.exe");
        _job = CreateKillOnCloseJob();
    }

    /// <summary>Make sure PresentMon is watching this process. Safe to call every second.</summary>
    public void EnsureRunningFor(int pid)
    {
        lock (_lock)
        {
            if (_process is { HasExited: false } && _pid == pid) return;
            if (_process is not null) StopLocked();
            if (!_gate.TryEnter(_clock.Elapsed.TotalSeconds)) return;

            if (!File.Exists(_exePath))
            {
                Fail("PresentMon.exe is missing from the tools folder.");
                return;
            }

            try
            {
                _feed.Reset();
                Interlocked.Exchange(ref _lastLineTicks, 0);
                var psi = new ProcessStartInfo(_exePath)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                foreach (var a in new[]
                         {
                             "--process_id", pid.ToString(System.Globalization.CultureInfo.InvariantCulture),
                             "--output_stdout", "--no_console_stats",
                             "--session_name", SessionName, "--stop_existing_session", "--terminate_on_proc_exit",
                         })
                    psi.ArgumentList.Add(a);

                var p = new Process { StartInfo = psi, EnableRaisingEvents = false };
                p.OutputDataReceived += (_, e) => OnLine(p, e.Data);
                p.ErrorDataReceived += (_, e) => OnErrorLine(p, e.Data);
                p.Start();
                _sessionMayExist = true;
                if (_job != IntPtr.Zero) NativeMethods.AssignProcessToJobObject(_job, p.Handle);
                try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                // Set before reading starts: the reader callbacks drop lines from any process that is not _process,
                // and the very first line is the CSV header.
                _process = p;
                _pid = pid;
                LastError = null;
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                Log.Write($"PresentMon started for process {pid}.");
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
            {
                Fail("PresentMon could not start: " + e.Message);
                StopLocked();
            }
        }
    }

    /// <summary>Stops measuring. After this returns there is no PresentMon process and no trace session of ours.</summary>
    public void Stop()
    {
        lock (_lock) StopLocked();
    }

    /// <summary>Call once at startup: clears a trace session left behind if the app was ever killed mid-game.</summary>
    public void CleanStart()
    {
        lock (_lock)
        {
            _sessionMayExist = true;
            StopLocked();
        }
    }

    private void StopLocked()
    {
        var p = _process;
        _process = null;
        _pid = null;
        if (p is not null)
        {
            try { if (!p.HasExited) { p.Kill(entireProcessTree: true); p.WaitForExit(2000); } }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or AggregateException)
            {
                Log.Write("PresentMon did not stop cleanly: " + e.Message);
            }
            finally { p.Dispose(); }
            Log.Write("PresentMon stopped.");
        }

        // Killing PresentMon can leave its Windows trace session running. Stop it by name.
        if (_sessionMayExist)
        {
            _sessionMayExist = false;
            StopTraceSession();
        }
        _feed.Reset();
        Interlocked.Exchange(ref _lastLineTicks, 0);
    }

    private static void StopTraceSession()
    {
        try
        {
            var psi = new ProcessStartInfo("logman.exe") { UseShellExecute = false, CreateNoWindow = true };
            psi.ArgumentList.Add("stop");
            psi.ArgumentList.Add(SessionName);
            psi.ArgumentList.Add("-ets");
            using var p = Process.Start(psi);
            p?.WaitForExit(3000);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Write("Could not run logman to stop the trace session: " + e.Message);
        }
    }

    private void OnLine(Process source, string? line)
    {
        if (line is null) return;
        if (!ReferenceEquals(source, _process)) return; // a line from a PresentMon we already stopped
        Interlocked.Exchange(ref _lastLineTicks, _clock.ElapsedTicks);
        _feed.OnLine(line);
        if (_feed.Error is string err)
        {
            string message = "PresentMon said: " + err;
            if (LastError != message) Fail(message);
        }
    }

    private void OnErrorLine(Process source, string? line)
    {
        if (string.IsNullOrWhiteSpace(line) || !ReferenceEquals(source, _process)) return;
        Fail("PresentMon said: " + line.Trim());
    }

    private void Fail(string message)
    {
        LastError = message;
        Log.Write(message);
    }

    private static IntPtr CreateKillOnCloseJob()
    {
        try
        {
            IntPtr job = NativeMethods.CreateJobObjectW(IntPtr.Zero, null);
            if (job == IntPtr.Zero) return IntPtr.Zero;
            var info = new NativeMethods.JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            info.BasicLimitInformation.LimitFlags = NativeMethods.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
            NativeMethods.SetInformationJobObject(job, NativeMethods.JobObjectExtendedLimitInformation, ref info,
                (uint)Marshal.SizeOf<NativeMethods.JOBOBJECT_EXTENDED_LIMIT_INFORMATION>());
            return job;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return IntPtr.Zero; }
    }

    public void Dispose() => Stop();
}
