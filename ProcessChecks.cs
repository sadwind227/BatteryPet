// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sadwind227
namespace BatteryPet;

// Offline coverage for auxiliary-process failures and refresh serialization.
// No real helper process, hardware or agent is started here.
static class ProcessChecks
{
    public static List<string> Run()
    {
        var checks = new List<string>();
        void Require(bool ok, string message) { if (!ok) throw new Exception(message); checks.Add(message); }
        void Expect<T>(Action action, string message) where T : Exception
        {
            try { action(); } catch (Exception ex) when (ex is T) { checks.Add(message); return; }
            throw new Exception(message);
        }
        void RunProcess(NativeProcess.IComponentProcess component, TimeSpan timeout, CancellationToken token = default)
            => NativeProcess.Read(component, timeout, token).GetAwaiter().GetResult();

        Require(RunJson(new FakeProcess("{\"percent\":42,\"id\":\"device\"}")).GetProperty("percent").GetInt32() == 42, "组件正常 JSON 结果返回给调用方");
        Expect<System.Text.Json.JsonException>(() => RunProcess(new FakeProcess("not-json"), TimeSpan.FromSeconds(1)), "组件非法 JSON 明确失败，不当作空结果");
        Expect<IOException>(() => RunProcess(new FakeProcess("{}", "boom", exitCode: 3), TimeSpan.FromSeconds(1)), "组件非零退出报错并带退出码");
        var silent = new FakeProcess("{\"ok\":true}", "warning only", exitCode: 0);
        Require(RunJson(silent).GetProperty("ok").GetBoolean(), "组件 stderr 噪声不影响成功结果");
        var hanging = new FakeProcess("partial", neverExits: true);
        Expect<TimeoutException>(() => RunProcess(hanging, TimeSpan.FromMilliseconds(100)), "组件超时按超时报告，不等待到固定尽头");
        Require(hanging.Killed && hanging.ExitWaited, "组件超时后终止进程并有界等待退出");
        try { NativeProcess.Read(new FakeProcess("{}", neverExits: true), TimeSpan.FromMilliseconds(50), CancellationToken.None, "HID 读取超时").GetAwaiter().GetResult(); Require(false, "自定义超时文案应抛出异常"); }
        catch (TimeoutException ex) { Require(ex.Message == "HID 读取超时", "支持按组件类型自定义超时提示"); }
        var oversized = new FakeProcess(new string('x', 2_100_000));
        Expect<InvalidDataException>(() => RunProcess(oversized, TimeSpan.FromSeconds(2)), "组件输出超限拒绝接收");
        Require(oversized.Killed, "输出超限时终止组件，不继续累积内存");
        using (var cancelled = new CancellationTokenSource()) { cancelled.Cancel(); Expect<OperationCanceledException>(() => RunProcess(new FakeProcess("{}"), TimeSpan.FromSeconds(1), cancelled.Token), "退出取消传播为取消，不伪装成组件失败"); }
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.CancelAfter(30);
            Expect<OperationCanceledException>(() => RunProcess(new FakeProcess("{}", neverExits: true), TimeSpan.FromSeconds(30), cancelled.Token), "用户取消优先于超时归因");
        }

        // RefreshPump: one request in flight, duplicates dropped, queued device runs after, full refresh absorbs queue.
        var started = new List<string?>();
        var release = new TaskCompletionSource();
        var pump = new RefreshPump();
        pump.Request("A");
        var run = pump.RunAsync(async request => { started.Add(request.DeviceId); if (started.Count == 1) await release.Task; }, CancellationToken.None);
        Require(started.SequenceEqual(new[] { "A" }) && pump.Busy && pump.ActiveTarget == "A", "刷新泵一次只执行一个请求，记录活动目标");
        pump.Request("A"); pump.Request("B"); pump.Request("B");
        Require(pump.HasWork && started.Count == 1, "在途目标去重，其他设备排队等待");
        release.SetResult();
        run.GetAwaiter().GetResult();
        Require(started.SequenceEqual(new[] { "A", "B" }) && !pump.Busy && pump.ActiveTarget == null, "刷新泵串行执行排队请求并在结束时清空活动目标");
        started.Clear();
        pump.Request("A"); pump.Request("B");
        var full = pump.RunAsync(request => { started.Add(request.DeviceId); return Task.CompletedTask; }, CancellationToken.None);
        full.GetAwaiter().GetResult();
        Require(started.SequenceEqual(new[] { "A", "B" }), "单设备请求按入队顺序执行");
        pump.Request("A"); pump.Request(null); pump.Request("B");
        started.Clear();
        pump.RunAsync(request => { started.Add(request.DeviceId); return Task.CompletedTask; }, CancellationToken.None).GetAwaiter().GetResult();
        Require(started.SequenceEqual(new string?[] { null }) && !pump.HasWork, "全量请求吸收等待中的单设备请求");
        using (var exit = new CancellationTokenSource())
        {
            pump.Request("A"); exit.Cancel();
            pump.Cancel();
            started.Clear();
            pump.RunAsync(request => { started.Add(request.DeviceId); return Task.CompletedTask; }, exit.Token).GetAwaiter().GetResult();
            Require(started.Count == 0 && !pump.Busy, "退出时取消不启动排队任务");
        }
        var cancelledRun = new CancellationTokenSource(); cancelledRun.Cancel();
        pump.Request("C");
        pump.RunAsync(request => { started.Add(request.DeviceId); return Task.CompletedTask; }, cancelledRun.Token).GetAwaiter().GetResult();
        Require(started.Count == 0 && pump.HasWork, "取消后不消费队列，供退出清理显式丢弃");
        pump.Cancel();
        Require(!pump.HasWork, "退出清理丢弃剩余请求");

        // Bluetooth helper process: streaming JSON progress plus failure handling.
        ScanResult Bt(string output, TimeSpan? timeout = null, int exitCode = 0, bool neverExits = false, CancellationToken token = default)
            => ProviderRunner.ReadBluetooth(new FakeProcess(output, "", exitCode, neverExits), timeout ?? TimeSpan.FromSeconds(1), token).GetAwaiter().GetResult();
        var bt = Bt("{\"devices\":[{\"id\":\"bt:a\",\"percent\":40}],\"message\":\"first\"}\n{\"devices\":[{\"id\":\"bt:a\",\"percent\":41}],\"message\":\"last\"}\n");
        Require(bt.devices.Single().percent == 41 && bt.message == "last", "蓝牙辅助进程按行接收进度并采用最后一次结果");
        var btTimeout = Bt("{\"devices\":[{\"id\":\"bt:a\",\"percent\":40}],\"message\":\"\"}\n", TimeSpan.FromMilliseconds(100), neverExits: true);
        Require(btTimeout.devices.Single().percent == 40 && btTimeout.message.Contains("超时"), "蓝牙查询超时保留本轮已取得的读数");
        var btBad = new FakeProcess("{\"devices\":[{\"id\":\"bt:a\",\"percent\":40}],\"message\":\"\"}\n{not-json\n");
        var btParsed = ProviderRunner.ReadBluetooth(btBad, TimeSpan.FromSeconds(1), CancellationToken.None).GetAwaiter().GetResult();
        Require(btParsed.devices.Single().percent == 40 && btParsed.message.Contains("无法解析") && btBad.Killed, "蓝牙进度行非法时保留已读值并终止组件");
        var btCrash = Bt("{\"devices\":[{\"id\":\"bt:a\",\"percent\":40}],\"message\":\"\"}\n", exitCode: 3);
        Require(btCrash.devices.Single().percent == 40 && btCrash.message.Contains("异常退出"), "蓝牙组件异常退出时保留已读值");
        Expect<Exception>(() => Bt("", exitCode: 3), "蓝牙组件异常退出且无结果时报告失败");
        Expect<Exception>(() => Bt(""), "蓝牙组件未返回任何结果时报告失败");
        Expect<InvalidDataException>(() => Bt("{\"devices\":[],\"message\":\"" + new string('x', 1_000_001) + "\"}\n"), "蓝牙输出超限拒绝接收");
        using (var cancelledBt = new CancellationTokenSource())
        {
            cancelledBt.Cancel();
            Expect<OperationCanceledException>(() => Bt("{\"devices\":[],\"message\":\"\"}\n", token: cancelledBt.Token), "蓝牙退出取消传播为取消，不伪装成超时成功");
        }
        var stuckBt = ProviderRunner.ReadBluetooth(new StuckPipeProcess(), TimeSpan.FromMilliseconds(80), CancellationToken.None).GetAwaiter().GetResult();
        Require(stuckBt.message.Contains("超时"), "蓝牙进程忽略终止且管道阻塞时有界返回，不死锁");

        System.Text.Json.JsonElement RunJson(NativeProcess.IComponentProcess component) => NativeProcess.Read(component, TimeSpan.FromSeconds(1), CancellationToken.None).GetAwaiter().GetResult();
        return checks.Select(s => "进程 · " + s).ToList();
    }

    sealed class FakeProcess : NativeProcess.IComponentProcess
    {
        readonly StringReader output;
        readonly StringReader error;
        readonly bool neverExits;
        public FakeProcess(string output = "", string error = "", int exitCode = 0, bool neverExits = false)
        {
            this.output = new(output); this.error = new(error); ExitCode = exitCode; this.neverExits = neverExits;
        }
        public bool Killed { get; private set; }
        public bool ExitWaited { get; private set; }
        public TextReader Output => output;
        public TextReader Error => error;
        public int ExitCode { get; private set; }
        public async Task WaitForExitAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Killed || !neverExits) { ExitWaited = true; return; }
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }
        public void Kill() { Killed = true; ExitCode = -1; }
        public void Dispose() { }
    }
    sealed class BlockedReader : TextReader
    {
        public override ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken) => new(new TaskCompletionSource<string?>().Task);
        public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default) => new(new TaskCompletionSource<int>().Task);
    }
    sealed class StuckPipeProcess : NativeProcess.IComponentProcess
    {
        public TextReader Output { get; } = new BlockedReader();
        public TextReader Error { get; } = new BlockedReader();
        public int ExitCode => -1;
        public Task WaitForExitAsync(CancellationToken cancellationToken) => Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        public void Kill() { }
        public void Dispose() { }
    }
}
