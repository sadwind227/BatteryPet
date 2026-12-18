// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sadwind227
using System.Diagnostics;
using System.ComponentModel;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace BatteryPet;

static class ProviderRunner
{
    public static Task<ScanResult> Read(Action<Process?> track, CancellationToken cancellationToken = default)
        => Collect(ReadHid(track, cancellationToken), ReadBluetooth(cancellationToken), cancellationToken);

    public static Task<ScanResult> ReadDevice(string id, Action<Process?> track, CancellationToken cancellationToken = default)
    {
        if (id.StartsWith("bluetooth:", StringComparison.Ordinal)) return ReadBluetooth(cancellationToken, id);
        if (id.StartsWith("extension:", StringComparison.Ordinal)) return NativeAdapters.ScanInstalled(cancellationToken, id);
        return ReadHid(track, cancellationToken, id);
    }

    static async Task<ScanResult> ReadHid(Action<Process?> track, CancellationToken token, string? targetId = null)
    {
        ScanResult builtin;
        try { var args = targetId == null ? new[] { "--hid-scan" } : new[] { "--hid-scan", targetId }; var payload = await NativeProcess.Json(args, TimeSpan.FromSeconds(25), token, track, "HID 读取超时，请唤醒设备后重试"); if (payload.TryGetProperty("error", out var error)) throw new IOException(error.GetString()); builtin = payload.Deserialize<ScanResult>() ?? new(); }
        catch (Exception ex) when (!token.IsCancellationRequested) { builtin = new() { message = "2.4G/HID 读取失败：" + ex.Message }; }
        return targetId != null ? builtin : Merge(new[] { builtin, await NativeAdapters.ScanInstalled(token) });
    }

    public static async Task<ScanResult> Collect(Task<ScanResult> hidTask, Task<ScanResult> bluetoothTask, CancellationToken cancellationToken = default)
    {
        var hid = Guard(hidTask, "2.4G/HID", cancellationToken);
        var bluetooth = Guard(bluetoothTask, "蓝牙", cancellationToken);
        return Merge(await Task.WhenAll(hid, bluetooth));
    }

    static async Task<ScanResult> Guard(Task<ScanResult> task, string label, CancellationToken cancellationToken)
    {
        try { return await task; }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return new() { message = label + "读取失败：" + ex.Message };
        }
    }

    public static ScanResult Merge(IEnumerable<ScanResult> sources) => new()
    {
        devices = sources.SelectMany(s => s.devices).Where(r => r.percent is >= 0 and <= 100)
            .GroupBy(r => r.id).Select(g => g.OrderByDescending(r => r.fresh).First()).ToList(),
        deviceErrors = sources.SelectMany(s => s.deviceErrors).GroupBy(e => e.Key).ToDictionary(g => g.Key, g => g.First().Value),
        message = string.Join("；", sources.Select(s => s.message).Where(s => !string.IsNullOrWhiteSpace(s)))
    };

    static async Task<ScanResult> ReadBluetooth(CancellationToken cancellationToken, string? targetId = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "BatteryPet.exe"))
        {
            WorkingDirectory = AppContext.BaseDirectory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        start.ArgumentList.Add("--bluetooth-scan");
        if (targetId != null) start.ArgumentList.Add(targetId);
        using var process = new Process { StartInfo = start };
        process.Start();
        return await ReadBluetooth(new NativeProcess.Component(process), TimeSpan.FromSeconds(12), cancellationToken);
    }

    // Streaming helper read, injectable so timeout / malformed line / crash / oversize /
    // cancellation paths are covered offline without starting a real BLE scan.
    internal static async Task<ScanResult> ReadBluetooth(NativeProcess.IComponentProcess component, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using (component)
        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            deadline.CancelAfter(timeout);
            using var stop = deadline.Token.Register(() => { try { component.Kill(); } catch { } });
            ScanResult? latest = null;
            Exception? parseError = null;
            async Task ReadProgress()
            {
                int bytes = 0;
                while (await component.Output.ReadLineAsync() is string line)
                {
                    bytes += line.Length;
                    if (bytes > 1_000_000) { try { component.Kill(); } catch { } throw new InvalidDataException("蓝牙结果超过大小限制"); }
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    try { latest = JsonSerializer.Deserialize<ScanResult>(line) ?? latest; }
                    catch (JsonException ex) { parseError = ex; try { component.Kill(); } catch { } return; }
                }
            }
            var output = ReadProgress();
            var errors = Bounded(component.Error, 100_000);
            bool timedOut = false;
            try { await component.WaitForExitAsync(deadline.Token); }
            catch (OperationCanceledException)
            {
                timedOut = true;
                try { component.Kill(); } catch { }
                try { await component.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2)); } catch (TimeoutException) { }
                try { await Task.WhenAll(output, errors).WaitAsync(TimeSpan.FromSeconds(2)); } catch (TimeoutException) { }
            }
            string error = "";
            if (!timedOut)
            {
                await output;
                error = await errors;
            }


            cancellationToken.ThrowIfCancellationRequested();
            if (timedOut)
            {
                latest ??= new();
                latest.message += "；蓝牙查询超时，保留本轮已取得的读数，请连接并唤醒设备后重试";
                return latest;
            }
            if (parseError != null)
            {
                // A malformed progress line stops parsing but keeps readings already streamed.
                latest ??= new();
                latest.message += "；蓝牙组件输出无法解析，保留本轮已取得的读数";
                return latest;
            }
            if (component.ExitCode != 0)
            {
                // A crashed helper must not discard readings that were already emitted.
                if (latest == null || latest.devices.Count == 0) throw new Exception("蓝牙组件退出：" + component.ExitCode + " " + error[..Math.Min(error.Length, 200)]);
                latest.message += "；蓝牙组件异常退出：" + component.ExitCode;
                return latest;
            }
            return latest ?? throw new Exception("蓝牙组件未返回结果");
        }
    }

    static async Task<string> Bounded(TextReader reader, int limit)
    {
        var text = new StringBuilder(); var buffer = new char[4096]; int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory(0, buffer.Length))) > 0)
            if (text.Length < limit) text.Append(buffer, 0, Math.Min(count, limit - text.Length));
        return text.ToString();
    }

    public static void Log(string message)
    {
        try
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryPet", "last-read.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, $"{DateTime.Now:O}\nProvider: native Windows HID + Bluetooth\n{message}");
        }
        catch { }
    }
}
