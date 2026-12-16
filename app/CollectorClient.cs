using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace NetCenter;

internal sealed class CollectorClient(string script, Preferences preferences)
{
    public async Task ObserveAsync(Action<NetworkSnapshot> receive, Action<string> unavailable,
        CancellationToken stop)
    {
        var delay = 1;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await ReadAsync(snapshot =>
                {
                    delay = 1;
                    receive(snapshot);
                }, stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException
                or System.ComponentModel.Win32Exception or JsonException) { }
            if (stop.IsCancellationRequested) break;
            unavailable($"采集中断，{delay} 秒后重试。请检查采集脚本与配置。");
            try { await Task.Delay(TimeSpan.FromSeconds(delay), stop); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
            delay = Math.Min(30, delay * 2);
        }
    }

    private async Task ReadAsync(Action<NetworkSnapshot> receive, CancellationToken stop)
    {
        var exe = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        if (preferences.RefreshSeconds > 0)
            start.Environment["NETCENTER_REFRESH_SECONDS"] = preferences.RefreshSeconds.ToString(CultureInfo.InvariantCulture);
        if (preferences.PauseExternalProbes) start.Environment["NETCENTER_PAUSE_EXTERNAL"] = "1";
        using var owner = Process.GetCurrentProcess();
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
            "-File", script, "-ParentPid", owner.Id.ToString(CultureInfo.InvariantCulture),
            "-ParentStartTicks", owner.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture) })
            start.ArgumentList.Add(arg);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("无法启动采集程序");
        // Drain diagnostics without accumulating arbitrary output in memory.
        var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        var invalid = 0;
        var timeout = TimeSpan.FromSeconds(20);
        try
        {
            while (!stop.IsCancellationRequested)
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop);
                deadline.CancelAfter(timeout);
                var line = await process.StandardOutput.ReadLineAsync(deadline.Token);
                if (line == null) return;
                NetworkSnapshot snapshot;
                try { snapshot = NetworkSnapshot.Parse(line); }
                catch (JsonException) when (++invalid < 3) { continue; }
                invalid = 0;
                timeout = TimeSpan.FromSeconds(Math.Max(15, snapshot.RefreshSeconds + 10));
                receive(snapshot);
            }
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            throw new TimeoutException("采集超时");
        }
        finally
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            await process.WaitForExitAsync();
            await errors;
        }
    }
}
