// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sadwind227
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace BatteryPet;

static class Program
{
    [STAThread] static void Main(string[] args)
    {
        if (args.Contains("--runtime-info"))
        {
            using var output = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false));
            output.Write(JsonSerializer.Serialize(new { runtime = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), python = false, selfContained = File.Exists(Path.Combine(AppContext.BaseDirectory, "coreclr.dll")) })); return;
        }
        if (args.Length > 0 && args[0] is "--hid-scan" or "--adapter-read" or "--adapter-tool")
        {
            using var writer = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)) { AutoFlush = true };
            try
            {
                object result = args[0] switch
                {
                    "--hid-scan" => BatteryEngine.Scan(args.Length > 1 ? args[1] : null),
                    "--adapter-read" => NativeAdapters.Probe(NativeAdapters.Validate(NativeAdapters.Load(args[1])), args.Length > 2 ? args[2] : null),
                    _ => NativeAdaptation.Execute(args[1..]).GetAwaiter().GetResult()
                };
                writer.WriteLine(JsonSerializer.Serialize(result));
            }
            catch (Exception ex) { writer.WriteLine(JsonSerializer.Serialize(new { error = ex.Message })); }
            return;
        }
        if (args.Contains("--bluetooth-scan"))
        {
            using var writer = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)) { AutoFlush = true };
            try
            {
                var result = BluetoothBatteryProvider.Scan(progress: result => writer.WriteLine(JsonSerializer.Serialize(result)), targetId: args.Length > 1 ? args[1] : null);
                writer.WriteLine(JsonSerializer.Serialize(result));
            }
            catch (Exception ex) { writer.WriteLine(JsonSerializer.Serialize(new ScanResult { message = "蓝牙读取失败：" + ex.Message })); }
            return;
        }
        ApplicationConfiguration.Initialize();
        if (args.Contains("--ui-check")) { UiChecks.Run(); return; }
        if (args.Contains("--icon-check")) { IconPreview.Export(); return; }
        if (args.Contains("--adapt-check")) { AdaptationChecks.Run(); return; }
        if (args.Contains("--diagnose"))
        {
            try { var result = ProviderRunner.Read(_ => { }).GetAwaiter().GetResult(); File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "诊断结果.json"), JsonSerializer.Serialize(result)); }
            catch (Exception e) { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "诊断结果.json"), e.ToString()); }
            return;
        }
        using var mutex = new Mutex(true, args.Contains("--demo") ? "BatteryPet.Desktop.Demo" : "BatteryPet.Desktop.v1", out bool first);
        if (!first)
        {
            bool quiet = args.Contains("--autostart") || args.Contains("--silent");
            try
            {
                string name = args.Contains("--demo") ? "settings-demo.json" : "settings.json";
                string config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryPet", name);
                quiet |= JsonSerializer.Deserialize<Preferences>(File.ReadAllText(config))?.SilentStart == true;
            }
            catch { }
            if (!quiet) MessageBox.Show("电量桌宠已经在运行，请查看系统托盘。", "电量桌宠");
            return;
        }
        Application.Run(new App(args.Contains("--demo"), args.Contains("--silent")));
    }
}

sealed class Preferences
{
    public bool CheckUpdates { get; set; } = true;
    public bool DownloadUpdates { get; set; }
    public bool HideInactiveBluetooth { get; set; } = true;
    public List<string> DeviceOrder { get; set; } = new();
    public bool Pet { get; set; } = true;
    public int X { get; set; } = -1;
    public int Y { get; set; } = -1;
    public bool PetPositionSaved { get; set; }
    public int PetSize { get; set; } = 100;
    public string PetTheme { get; set; } = "薄荷海";
    public bool PetTopMost { get; set; } = true;
    public bool PetAnimate { get; set; } = true;
    public int BubbleSeconds { get; set; } = 6;
    public int RefreshSeconds { get; set; } = 60;
    public bool AutoStart { get; set; }
    public bool SilentStart { get; set; }
    public string PetImagePath { get; set; } = "";
    public string PetImageName { get; set; } = "";
    public bool ClickSoundEnabled { get; set; }
    public string ClickSoundPath { get; set; } = "";
    public string ClickSoundName { get; set; } = "";
    public Dictionary<string, DeviceSettings> Devices { get; set; } = new();
}
sealed class DeviceSettings
{
    public bool Hidden { get; set; }
    public string Style { get; set; } = "数字";
    public int Threshold { get; set; } = 20;
    public bool Notify { get; set; } = true;
    public bool Show { get; set; } = true;
}
sealed class Reading
{
    public string id { get; set; } = "";
    public string name { get; set; } = "外设";
    public int? percent { get; set; }
    public bool charging { get; set; }
    public string status { get; set; } = "未知";
    public string connection { get; set; } = "HID";
    public bool fresh { get; set; } = true;
    public bool charge_known { get; set; } = true;
    public string source { get; set; } = "";
    public DateTimeOffset? queriedAt { get; set; }
    public DateTimeOffset? sampledAt { get; set; }
}
sealed class ScanResult
{
    public List<Reading> devices { get; set; } = new();
    public string message { get; set; } = "";
    public List<string> attemptedDeviceIds { get; set; } = new();
    public Dictionary<string, string> deviceErrors { get; set; } = new();
    public Dictionary<string, string> outcomes { get; set; } = new();
}
sealed record RefreshRequest(string Scope, string? DeviceId);
sealed class RefreshBacklog
{
    bool all;
    readonly HashSet<string> devices = new(StringComparer.Ordinal);
    public bool HasWork => all || devices.Count != 0;
    public void Enqueue(string? id, bool busy, string? activeTarget)
    {
        if (busy && (activeTarget == null || id == activeTarget)) return;
        if (id == null) { all = true; devices.Clear(); }
        else if (!all) devices.Add(id);
    }
    public RefreshRequest Take()
    {
        if (all) { all = false; devices.Clear(); return new("all", null); }
        string id = devices.First(); devices.Remove(id); return new("device", id);
    }
    public void Clear() { all = false; devices.Clear(); }
}

// Single worker for every refresh request. Requests are serialized even when they
// target different sources, so one receiver/handle is never queried concurrently;
// duplicates of the in-flight target are dropped and a queued full refresh absorbs
// queued device requests. Cancellation stops taking new work and drops the queue.
sealed class RefreshPump
{
    readonly RefreshBacklog backlog = new();
    public bool Busy { get; private set; }
    public string? ActiveTarget { get; private set; }
    public bool HasWork => backlog.HasWork;
    public void Request(string? id) => backlog.Enqueue(id, Busy, ActiveTarget);
    public void Cancel() => backlog.Clear();
    public async Task RunAsync(Func<RefreshRequest, Task> execute, CancellationToken cancellationToken)
    {
        if (Busy) return;
        Busy = true;
        try
        {
            while (!cancellationToken.IsCancellationRequested && backlog.HasWork)
            {
                var request = backlog.Take();
                ActiveTarget = request.DeviceId;
                await execute(request);
            }
        }
        finally { Busy = false; ActiveTarget = null; }
    }
}
readonly record struct TrayIconKey(int? Percent, int Threshold, string Style, bool Fresh, bool Charging, int Size);
sealed class DeviceState
{
    public Reading Reading = new();
    public DateTime Updated;
    public DateTimeOffset? QueriedAt;
    public DateTimeOffset? LastSuccessAt;
    public string LastError = "";
    public bool Fresh;
    public bool Alerted;
    public NotifyIcon Tray = new();
    public Icon? Icon;
    public TrayIconKey? IconKey;

    public string TimeText()
    {
        string sample = Reading.sampledAt is { } time ? $"采样 {time.ToLocalTime():HH:mm:ss}" : "采样时间未知";
        if (Reading.source == "windows-report" && LastError.Length == 0) return QueriedAt is { } check ? $"检查于 {check.ToLocalTime():HH:mm:ss} · {sample}" : sample;
        return LastSuccessAt is { } success ? $"{(Fresh ? "读取于" : "上次读取")} {success.ToLocalTime():HH:mm:ss} · {sample}" : sample;
    }
    public string StatusText() => Fresh ? (Reading.charge_known && Reading.charging ? "充电中" : Reading.status) :
        LastError == "鼠标离线" ? "已离线 · 保留上次读数" :
        LastError is ("未响应，可能休眠或离线" or "未收到有效应答，可能休眠或离线" or "雷蛇查询未成功，可能休眠或离线" or "无有效电量，可能休眠或离线") && Reading.source == "hid" ? "未响应 · 可能休眠或离线 · 保留上次读数" :
        LastError.Length == 0 && Reading.source == "windows-report" && Reading.status.Contains("未确认在线", StringComparison.Ordinal) ? "Windows 报告值 · 未确认在线" : "读取失败 · 保留上次读数";

    public void ApplyReading(Reading read, DateTimeOffset fallbackTime)
    {
        if (read.source.Length == 0) read.source = read.status.StartsWith("Windows 报告", StringComparison.Ordinal) ? "windows-report" : read.connection == "蓝牙 BLE" ? "ble" : read.id.StartsWith("extension:", StringComparison.Ordinal) ? "extension" : "hid";
        Reading = read; Fresh = read.fresh; QueriedAt = read.queriedAt ?? fallbackTime; LastError = "";
        if (read.fresh) { LastSuccessAt = QueriedAt; Updated = QueriedAt.Value.LocalDateTime; }
    }

    public void ApplyFailure(DateTimeOffset queriedAt, string error)
    {
        Fresh = false; QueriedAt = queriedAt; LastError = error;
    }
}

static class RefreshResults
{
    internal static void Apply(Dictionary<string, DeviceState> devices, RefreshRequest request, ScanResult result,
        DateTimeOffset now, Func<Reading, DeviceState> create, Action<string, DeviceState> observed)
    {
        string? target = request.DeviceId;
        var byId = new Dictionary<string, Reading>(StringComparer.Ordinal);
        foreach (var r in result.devices)
        {
            if (r.percent is not (>= 0 and <= 100) || (target != null && r.id != target)) continue;
            if (!byId.TryGetValue(r.id, out var existing) || (!existing.fresh && r.fresh)) byId[r.id] = r;
        }
        result.attemptedDeviceIds = target == null ? devices.Keys.Concat(byId.Keys).Distinct().ToList() : new() { target };
        result.outcomes.Clear();
        foreach (var id in result.attemptedDeviceIds)
        {
            if (byId.TryGetValue(id, out var read))
            {
                result.outcomes[id] = read.fresh ? "success" : "online-unknown";
                if (!devices.TryGetValue(id, out var state)) devices.Add(id, state = create(read));
                state.ApplyReading(read, now);
                observed(id, state);
            }
            else
            {
                result.outcomes[id] = "unavailable";
                if (devices.TryGetValue(id, out var previous)) previous.ApplyFailure(now, result.deviceErrors.GetValueOrDefault(id, result.message));
            }
        }



        {



        }

        {



        }
    }
}

static class BatteryAlert
{
    internal static (bool notify, bool alerted) Evaluate(Reading reading, bool fresh, DateTime updated, DateTime now, DeviceSettings settings, bool alerted, bool demo)
    {
        if (!fresh || reading.percent is not (>= 0 and <= 100) || now - updated > TimeSpan.FromMinutes(2)) return (false, alerted);
        if (reading.percent >= Math.Min(100, settings.Threshold + 5)) alerted = false;
        if (!demo && settings.Notify && !(reading.charge_known && reading.charging) && reading.percent < settings.Threshold && !alerted)
            return (true, true);
        return (false, alerted);
    }
}

sealed partial class App : ApplicationContext
{
    const int MinRefreshSeconds = 30, MaxRefreshSeconds = 3600;
    readonly string config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryPet", "settings.json");
    readonly Preferences prefs;
    readonly Dictionary<string, DeviceState> devices = new();
    readonly NotifyIcon manager = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 60000 };
    readonly Form dispatcher = new();
    readonly PetWindow pet;
    DashboardForm? panel;
    bool closing;
    readonly RefreshPump pump = new();
    readonly bool demo;
    string message = "准备读取设备…";
    string? focused;
    Process? worker;
    readonly CancellationTokenSource shutdown = new();

    public App(bool demo, bool forcedSilent = false)
    {
        this.demo = demo;
        if (demo) config = Path.Combine(Path.GetDirectoryName(config)!, "settings-demo.json");
        try { prefs = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(config)) ?? new(); }
        catch { prefs = new(); }
        lastCheckUpdates = prefs.CheckUpdates; lastDownloadUpdates = prefs.DownloadUpdates;
        if (!demo) { try { prefs.AutoStart = StartupRegistration.IsEnabled(); } catch { prefs.AutoStart = false; } }
        var startup = StartupPolicy.Resolve(prefs, forcedSilent, demo);
        _ = dispatcher.Handle;
        prefs.PetSize = Math.Clamp(prefs.PetSize, 60, 180);
        prefs.BubbleSeconds = Math.Clamp(prefs.BubbleSeconds, 3, 15);
        prefs.RefreshSeconds = Math.Clamp(prefs.RefreshSeconds, MinRefreshSeconds, MaxRefreshSeconds);
        timer.Interval = prefs.RefreshSeconds * 1000;
        pet = new PetWindow(prefs, PetReading, Refresh, OpenPanel, TogglePet, SavePosition, ApplyPetSettings);
        var area = Screen.PrimaryScreen!.WorkingArea;
        bool hasPosition = prefs.PetPositionSaved || prefs.X != -1 || prefs.Y != -1;
        pet.Location = hasPosition ? new Point(prefs.X, prefs.Y) : area.Location;
        if (!hasPosition || !Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(pet.Bounds))) pet.MoveToBottomRight();
        pet.EnsureOnScreen();
        manager.Icon = PixelIcon.Create(null, 20, "圆环", true, false);
        manager.Text = demo ? "电量桌宠 · 模拟演示" : "电量桌宠";
        manager.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) OpenPanel(); };
        manager.Visible = true;
        if (startup.ShowPet) pet.Show();
        manager.ContextMenuStrip = CommonMenu();
        timer.Tick += (_, _) => Refresh(); timer.Start();
        updateTimer.Tick += (_, _) => CheckRelease(false);
        if (!demo) updateTimer.Start();
        dispatcher.BeginInvoke(() => { if (startup.ShowPanel) OpenPanel(); Refresh(); CheckRelease(false); });
    }

    DeviceSettings Settings(string id)
    {
        if (!prefs.Devices.TryGetValue(id, out var settings)) prefs.Devices[id] = settings = new();
        return settings;
    }
    void CheckAlert(DeviceState state, DeviceSettings settings)
    {
        var r = state.Reading;
        var result = BatteryAlert.Evaluate(r, state.Fresh, state.Updated, DateTime.Now, settings, state.Alerted, demo);
        state.Alerted = result.alerted;
        if (result.notify)
        {
            manager.ShowBalloonTip(6000, "设备电量偏低", $"{r.name} 剩余 {r.percent}%（提醒阈值 {settings.Threshold}%）", ToolTipIcon.Warning);
        }
    }
    void Save()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(config)!); File.WriteAllText(config + ".tmp", JsonSerializer.Serialize(prefs, new JsonSerializerOptions { WriteIndented = true })); File.Move(config + ".tmp", config, true); }
        catch (Exception e) { message = "设置保存失败：" + e.Message; UpdatePanel(); }
    }
    void SavePosition() { prefs.X = pet.Left; prefs.Y = pet.Top; prefs.PetPositionSaved = true; Save(); }
    void ApplyPetSettings()
    {
        pet.ApplySettings(); SavePosition(); panel?.SyncAppearance();
    }
    void ApplyRefreshSettings()
    {
        prefs.RefreshSeconds = Math.Clamp(prefs.RefreshSeconds, MinRefreshSeconds, MaxRefreshSeconds);
        timer.Stop();
        timer.Interval = prefs.RefreshSeconds * 1000;
        timer.Start();
        Save();
        UpdatePanel();
    }
    void SetAutoStart(bool enabled)
    {
        try { if (!demo) StartupRegistration.SetEnabled(enabled); prefs.AutoStart = enabled; Save(); }
        catch (Exception e) { MessageBox.Show("无法更改开机启动设置：" + e.Message, "电量桌宠", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        panel?.SyncAppearance();
    }
    void TogglePet() { prefs.Pet = !pet.Visible; if (prefs.Pet) pet.Show(); else pet.Hide(); Save(); panel?.SyncAppearance(); }
    ContextMenuStrip CommonMenu()
    {
        var menu = new ContextMenuStrip { Renderer = new SeaMenuRenderer() };
        menu.Items.Add("打开设备面板", null, (_, _) => OpenPanel());
        menu.Items.Add("刷新全部", null, (_, _) => Refresh());
        var showPetItem = new ToolStripMenuItem("显示桌宠", null, (_, _) => TogglePet());
        menu.Items.Add(showPetItem);
        menu.Opening += (_, _) => showPetItem.Checked = pet.Visible;
        menu.Items.Add("检查更新", null, (_, _) => CheckRelease(true));
        menu.Items.Add("打开更新目录", null, (_, _) => ShowUpdateLocation());
        menu.Items.Add("退出", null, (_, _) => ExitThread());
        return menu;
    }
    void Refresh() => QueueRefresh(null);
    void QueueRefresh(string? id)
    {
        if (closing) return;
        pump.Request(id);
        if (!pump.Busy) ProcessRefreshQueue();
    }
    async void ProcessRefreshQueue()
    {
        try { await pump.RunAsync(RefreshOnce, shutdown.Token); }
        catch (Exception e) { ProviderRunner.Log(e.ToString()); }
        finally { if (!closing) { UpdatePanel(); pet.DataChanged(); } }
    }
    async Task RefreshOnce(RefreshRequest request)
    {
        if (closing) return;
        string? target = request.DeviceId;
        message = "正在刷新…"; UpdatePanel(); pet.DataChanged();
        try
        {
            ScanResult result;
            if (demo) result = new() { message = "模拟演示 · 数值不是实际设备电量", devices = new() { new Reading { id = "demo", name = "演示鼠标（模拟）", percent = 68, status = "模拟数据" } } };
            else
            {
                result = target == null ? await ProviderRunner.Read(p => worker = p, shutdown.Token) : await ProviderRunner.ReadDevice(target, p => worker = p, shutdown.Token);
            }
            if (closing) return;
            var queriedAt = DateTimeOffset.UtcNow;
            RefreshResults.Apply(devices, request, result, queriedAt, read =>
            {
                if (!read.fresh && read.connection.StartsWith("蓝牙") && !prefs.Devices.ContainsKey(read.id)) prefs.Devices[read.id] = new DeviceSettings { Show = false };
                var state = new DeviceState(); var id = read.id;
                state.Tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) QueueRefresh(id); };
                focused ??= id; return state;
            }, (id, state) => CheckAlert(state, Settings(id)));
            message = result.message;
            ProviderRunner.Log(JsonSerializer.Serialize(result));
            if (target == null) { foreach (var pair in devices) UpdateTray(pair.Key, pair.Value); }
            else if (devices.TryGetValue(target, out var targetState)) UpdateTray(target, targetState);
        }
        catch (Exception e) { ProviderRunner.Log(e.ToString()); if (!closing) { message = e.Message; foreach (var pair in devices.Where(p => target == null || p.Key == target)) { pair.Value.ApplyFailure(DateTimeOffset.UtcNow, e.Message); UpdateTray(pair.Key, pair.Value); } } }
        finally { worker = null; if (!closing && pump.HasWork) { UpdatePanel(); pet.DataChanged(); } }
    }
    void UpdateTray(string id, DeviceState state)
    {
        var s = Settings(id); var r = state.Reading;
        var key = new TrayIconKey(r.percent, s.Threshold, s.Style, state.Fresh, r.charging, Math.Clamp(SystemInformation.SmallIconSize.Width, 16, 64));
        if (state.Icon == null || state.IconKey != key)
        {
            var old = state.Icon;
            state.Icon = PixelIcon.Create(r.percent, s.Threshold, s.Style, state.Fresh, r.charging);
            state.Tray.Icon = state.Icon;
            state.IconKey = key;
            old?.Dispose();
        }
        state.Tray.Visible = s.Show;


        string text = $"{r.name} · {r.percent}% · {state.StatusText()} · {state.TimeText()}";
        string trimmed = text[..Math.Min(text.Length, 63)];
        if (state.Tray.Text != trimmed) state.Tray.Text = trimmed;
        if (state.Tray.ContextMenuStrip == null)
        {
            var menu = CommonMenu();
            menu.Items.Insert(0, new ToolStripMenuItem("在桌宠中显示此设备", null, (_, _) => { focused = id; pet.DataChanged(); }));
            var styles = new ToolStripMenuItem("图标样式");
            var styleItems = new List<ToolStripMenuItem>();
            foreach (var style in new[] { "数字", "圆环", "电池" })
            {
                var item = new ToolStripMenuItem(style, null, (_, _) => { Settings(id).Style = style; Save(); UpdateTray(id, state); UpdatePanel(); });
                styleItems.Add(item);
                styles.DropDownItems.Add(item);
            }
            menu.Opening += (_, _) => { string current = Settings(id).Style; foreach (var item in styleItems) item.Checked = item.Text == current; };
            menu.Items.Insert(0, styles);
            state.Tray.ContextMenuStrip = menu;
        }






    }
    PetSnapshot PetReading()
    {
        if (focused == null || !devices.TryGetValue(focused, out var d))
            return new("等待设备连接", null, false, false, pump.Busy, "在设备面板查看连接状态", demo);
        return new(d.Reading.name, d.Reading.percent, d.Fresh, d.Reading.charging, pump.Busy && (pump.ActiveTarget == null || pump.ActiveTarget == focused),
            d.StatusText() + " · " + d.TimeText(), demo, Settings(focused).Threshold);
    }
    void OpenPanel()
    {
        if (panel == null)
        {
            panel = new DashboardForm(prefs, Refresh, TogglePet, ApplyPetSettings, ApplyRefreshSettings,
                id => { focused = id; pet.DataChanged(); UpdatePanel(); },
                (id, recheck) => { if (devices.TryGetValue(id, out var d)) { if (recheck) d.Alerted = false; CheckAlert(d, Settings(id)); UpdateTray(id, d); } Save(); },
                SetAutoStart, () => pet.Visible, () => CheckRelease(true), UpdatePreferences);
            panel.FormClosing += (_, e) => { if (!closing) { e.Cancel = true; panel.Hide(); } };
        }
        SyncPanel(); panel.Show(); panel.Activate();
    }
    void SyncPanel()
    {
        panel?.SetDevices(devices.Select(p => new DeviceView(p.Key, p.Value.Reading.name,
            p.Value.Reading.percent, p.Value.Fresh, p.Value.Reading.charging, p.Value.Updated,
            focused == p.Key, Settings(p.Key), p.Value.Reading.connection, p.Value.StatusText(), p.Value.TimeText())).ToList(), message, pump.Busy, demo);
    }
    void UpdatePanel()
    {
        if (panel == null) return;
        if (!panel.Visible) return;
        SyncPanel();
    }
    protected override void ExitThreadCore()
    {
        closing = true; updateTimer.Dispose(); pump.Cancel(); timer.Stop(); timer.Dispose();
        shutdown.Cancel();
        try { if (worker is { HasExited: false }) worker.Kill(true); } catch { }
        SavePosition(); foreach (var d in devices.Values) { d.Tray.ContextMenuStrip?.Dispose(); d.Tray.Dispose(); d.Icon?.Dispose(); }
        manager.ContextMenuStrip?.Dispose(); manager.Icon?.Dispose(); manager.Dispose(); pet.Close(); pet.Dispose(); panel?.Dispose(); dispatcher.Dispose(); base.ExitThreadCore();
    }
}

