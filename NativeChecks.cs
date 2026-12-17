// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sadwind227
using System.Text.Json.Nodes;
using System.Text;

namespace BatteryPet;

static class NativeChecks
{
    public static List<string> Run(string output)
    {
        var checks = new List<string>();
        EngineChecks.Run(Require);
        void Require(bool ok, string message) { if (!ok) throw new Exception(message); checks.Add(message); }
        void Reject(Action action, string message) { bool rejected = false; try { action(); } catch (Exception ex) when (ex is InvalidDataException or IOException or InvalidOperationException) { rejected = true; } Require(rejected, message); }
        var now = DateTime.Now; var setting = new DeviceSettings { Threshold = 20, Notify = true };
        var reading = new Reading { percent = 19, fresh = true, charging = true, charge_known = true };
        Require(!BatteryAlert.Evaluate(reading, true, now, now, setting, false, false).notify, "确认充电时低电量不提醒");
        reading.charge_known = false;
        var alert = BatteryAlert.Evaluate(reading, true, now, now, setting, false, false);
        Require(alert.notify && alert.alerted && !BatteryAlert.Evaluate(reading, true, now, now, setting, alert.alerted, false).notify, "充电未知时可提醒一次，同一区间去重");
        reading.percent = 20;
        Require(!BatteryAlert.Evaluate(reading, true, now, now, setting, false, false).notify, "阈值边界严格低于才提醒");
        reading.percent = 25;
        Require(!BatteryAlert.Evaluate(reading, true, now, now, setting, true, false).alerted, "恢复到阈值加五重新布防");
        reading.percent = 0;
        Require(!BatteryAlert.Evaluate(reading, false, now, now, setting, false, false).notify && BatteryAlert.Evaluate(reading, true, now, now, setting, false, false).notify, "旧值不提醒，当前 0% 保持有效");
        Require(!BatteryAlert.Evaluate(new Reading { percent = null }, true, now, now, setting, false, false).notify &&
            !BatteryAlert.Evaluate(new Reading { percent = 101 }, true, now, now, setting, false, false).notify, "未知或越界电量不参与提醒");
        var rearm = new Reading { percent = 22, fresh = true, charge_known = false };
        Require(BatteryAlert.Evaluate(rearm, true, now, now, new DeviceSettings { Threshold = 30, Notify = true }, false, false).notify,
            "修改阈值后按当前合格读数重新判断");
        rearm.percent = 19;
        Require(!BatteryAlert.Evaluate(rearm, true, now, now, new DeviceSettings { Threshold = 20, Notify = false }, false, false).notify &&
            BatteryAlert.Evaluate(rearm, true, now, now, setting, false, false).notify, "关闭提醒时通知，重新开启后按当前合格读数判断");
        var queue = new RefreshBacklog();
        queue.Enqueue("A", true, "A"); queue.Enqueue("B", true, "A"); queue.Enqueue("B", true, "A");
        Require(queue.HasWork && queue.Take() == new RefreshRequest("device", "B") && !queue.HasWork, "在途请求去重，其他设备排队且重复合并");
        queue.Enqueue("B", true, "A"); queue.Enqueue("C", true, "A"); queue.Enqueue(null, true, "A"); queue.Enqueue("D", true, "A");
        Require(queue.Take() == new RefreshRequest("all", null) && !queue.HasWork, "全量刷新覆盖等待中的单设备请求");
        queue.Enqueue("B", true, null); Require(!queue.HasWork, "全量刷新进行中不重复查询设备");
        queue.Enqueue("B", false, null); queue.Clear(); Require(!queue.HasWork, "退出时清空排队的刷新请求");
        var firstTime = new DateTimeOffset(2026, 11, 2, 12, 0, 0, TimeSpan.Zero); var later = firstTime.AddMinutes(1);
        var stateA = new DeviceState(); var stateB = new DeviceState();
        try
        {
            stateA.ApplyReading(new Reading { id = "a", percent = 0, source = "hid", queriedAt = firstTime }, later);
            stateB.ApplyReading(new Reading { id = "b", percent = 80, source = "ble", queriedAt = firstTime }, later);
            stateA.ApplyFailure(later, "timeout");
            Require(!stateA.Fresh && stateA.Reading.percent == 0 && stateA.LastSuccessAt == firstTime && stateA.QueriedAt == later && stateA.LastError == "timeout", "失败保留零电量与成功时间，单独记录查询时间和原因");
            Require(stateA.StatusText().Contains("读取失败") && stateA.TimeText().Contains("上次读取") && stateA.TimeText().Contains("采样时间未知"), "失败状态共用文案保留旧值并标明原因");
            Require(stateB.Fresh && stateB.Reading.percent == 80 && stateB.QueriedAt == firstTime && stateB.TimeText().Contains("采样时间未知"), "目标失败不改变另一个设备的状态，直读成功也不伪造采样时间");
            var stateMap = new Dictionary<string, DeviceState> { ["a"] = stateA, ["b"] = stateB };
            var targetedResult = new ScanResult { message = "无回复", devices = new() { new Reading { id = "b", percent = 99 } } };
            RefreshResults.Apply(stateMap, new("device", "a"), targetedResult, later, _ => throw new Exception("unexpected device"), (_, _) => { });
            Require(targetedResult.attemptedDeviceIds.SequenceEqual(new[] { "a" }) && targetedResult.outcomes["a"] == "unavailable" && stateB.Reading.percent == 80 && stateB.Fresh && stateB.QueriedAt == firstTime, "单设备完整结果合并只影响目标并拒绝非目标读数");
            var successfulResult = new ScanResult { devices = new() { new Reading { id = "a", percent = 100, source = "hid", queriedAt = later } } };
            RefreshResults.Apply(stateMap, new("device", "a"), successfulResult, later, _ => throw new Exception("unexpected device"), (_, _) => { });
            Require(successfulResult.outcomes["a"] == "success" && stateA.Reading.percent == 100 && stateA.Fresh && stateB.Reading.percent == 80, "目标成功更新自身并输出结果，不改变其他设备");
            stateA.LastSuccessAt = firstTime;
            stateA.ApplyReading(new Reading { id = "a", percent = 15, source = "windows-report", fresh = false, queriedAt = later, status = "Windows 报告值（未确认在线）" }, later);
            Require(!stateA.Fresh && stateA.Reading.sampledAt == null && stateA.LastSuccessAt == firstTime && stateA.StatusText().Contains("未确认在线") && stateA.TimeText().Contains("采样时间未知"), "未知在线系统报告不伪造设备采样时间或直接读取成功");
        }
        finally { stateA.Tray.Dispose(); stateB.Tray.Dispose(); }
        string root = Path.Combine(output, "native-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var resource = typeof(NativeChecks).Assembly.GetManifestResourceStream("BatteryPet.MigrationFixtures.json")!;
        using var reader = new StreamReader(resource); var fixtures = JsonNode.Parse(reader.ReadToEnd())!.AsArray();
        foreach (var fixture in fixtures)
            Require(NativeAdapters.Fingerprint(fixture!["adapter"]!.AsObject()) == fixture["fingerprint"]!.GetValue<string>(), "原 Python 适配指纹与 C# 一致（Unicode、转义与排序兼容）");
        var d = fixtures[0]!["adapter"]!.DeepClone().AsObject();
        var logitechTarget = NativeLogitech.Hash("receiver-a")[..16] + ":1";
        Require(NativeLogitech.IsTarget("receiver-a", 1, logitechTarget) && !NativeLogitech.IsTarget("receiver-a", 2, logitechTarget) && !NativeLogitech.IsTarget("receiver-b", 1, logitechTarget), "罗技单设备目标限定接收器和槽位");
        var extensionTarget = "extension:" + NativeAdapters.Fingerprint(d)[..12] + ":" + NativeLogitech.Hash("device-a")[..16];
        Require(NativeAdapters.IsTarget(d, "device-a", extensionTarget) && !NativeAdapters.IsTarget(d, "device-b", extensionTarget), "扩展单设备目标限定物理设备身份");
        var opens = new List<string>(); var fakeReceiver = new RecordingLogitechTransport();
        var receivers = new[] {
            new HidInterface("a", 0x046D, 0xC547, 0, 0xFF00, 2, 20, 20, 0, "", "receiver-a", "", ""),
            new HidInterface("b", 0x046D, 0xC547, 0, 0xFF00, 2, 20, 20, 0, "", "receiver-b", "", "") };
        var selected = NativeLogitech.Scan(receivers, logitechTarget, iface => { opens.Add(iface.Path); return fakeReceiver; });
        Require(opens.SequenceEqual(new[] { "a" }) && fakeReceiver.Slots.SequenceEqual(new[] { 1, 1, 1, 1, 1 }) && selected.devices.Single().percent == 66, "罗技实际扫描入口只打开目标接收器、核对电量功能并查询目标槽位");
        Reject(() => NativeLogitech.VerifiedBatteryFeature(new RecordingLogitechTransport { WrongFeature = true }, 1), "设备名功能误报为电量功能时拒绝读取，防止 G 的字节 71 被当成电量");
        Require(fakeReceiver.RequestIds.All(id => id is >= 1 and <= 15) && fakeReceiver.RequestIds.Zip(fakeReceiver.RequestIds.Skip(1)).All(p => p.First != p.Second), "相邻 HID++ 查询轮换非零请求标识");
        opens.Clear();
        var adapterInterfaces = new[] {
            new HidInterface("a", 0x1234, 0x5678, 1, 0xFF00, 2, 0, 0, 4, "", "device-a", "", ""),
            new HidInterface("b", 0x1234, 0x5678, 1, 0xFF00, 2, 0, 0, 4, "", "device-b", "", "") };
        var extensionRead = NativeAdapters.Probe(d, extensionTarget, adapterInterfaces, iface => { opens.Add(iface.Path); return new FakeAdapterTransport(); });
        Require(opens.SequenceEqual(new[] { "a" }) && extensionRead["percent"]!.GetValue<int>() == 55, "扩展实际试读入口只打开目标物理设备");
        var decoded = NativeAdapters.Decode(d, new byte[] { 9, 0, 0, 1 });
        Require(decoded["percent"]!.GetValue<int>() == 0 && decoded["charging"]!.GetValue<bool>(), "0% 有效值和充电掩码正确解码");
        Reject(() => NativeAdapters.Decode(d, new byte[] { 9, 0, 101, 0 }), "越界电量拒绝，不截断成 100%");
        Reject(() => NativeAdapters.Decode(d, new byte[] { 8, 0, 50, 0 }), "错误报告 ID 拒绝");
        Reject(() => NativeAdapters.Decode(d, new byte[] { 9, 50 }), "短报告拒绝");
        var bad = d.DeepClone().AsObject(); bad["execute"] = "ignored";
        Reject(() => NativeAdapters.Validate(bad), "候选不接受额外执行字段");
        bad = d.DeepClone().AsObject(); bad["device"]!["usage_page"] = 1;
        Reject(() => NativeAdapters.Validate(bad), "候选不能监听标准键鼠输入接口");
        bad = d.DeepClone().AsObject(); bad["report"]!["charge_mask"] = null;
        Reject(() => NativeAdapters.Validate(bad), "充电字段须成对提供");
        Require(!NativeAdapters.Status(d, root)["verified"]!.GetValue<bool>(), "无记录不允许启用");
        Reject(() => NativeAdapters.Enable(d, root), "未经验证的适配不能启用");
        JsonObject Observation(int percent, string key = "device-a", int firmware = 1) => new() { ["percent"] = percent, ["device_key"] = key, ["firmware"] = firmware, ["report_hash"] = "fixture" };
        NativeAdapters.Observe(d, Observation(80), 80, root); NativeAdapters.Observe(d, Observation(80), 80, root);
        Require(!NativeAdapters.Status(d, root)["verified"]!.GetValue<bool>(), "重复相同电量不计第二个值");
        NativeAdapters.Observe(d, Observation(79, "device-b"), 79, root); NativeAdapters.Observe(d, Observation(78, "device-a", 2), 78, root);
        Require(!NativeAdapters.Status(d, root)["verified"]!.GetValue<bool>(), "不同物理设备或固件记录不混合");
        NativeAdapters.Observe(d, Observation(79), 79, root); NativeAdapters.Enable(d, root);
        Require(NativeAdapters.Status(d,root)["matched_values"]!.ToJsonString() == "[79,80]" &&
            File.Exists(Path.Combine(root,"saved",NativeAdapters.Fingerprint(d)+".json")), "恢复已保存候选并显示同设备固件的两个实际对照值");
        string enabled = Path.Combine(root, "enabled", NativeAdapters.Fingerprint(d) + ".json");
        Require(File.Exists(enabled), "同设备两种不同电量可启用，使用原指纹文件名");
        NativeAdapters.Disable(d, root); Require(!File.Exists(enabled), "禁用只移除所选扩展");
        string receipt = Path.Combine(root, "verification", NativeAdapters.Fingerprint(d) + ".json");
        var original = NativeAdapters.Load(receipt); original["fingerprint"] = "wrong"; NativeAdapters.Save(receipt, original);
        Require(!NativeAdapters.Status(d, root)["verified"]!.GetValue<bool>(), "验证记录指纹不匹配时失效");
        Require(NativeLogitech.MissingMessage(new() { new("fixture", 0x046D, 0xC547, 0, 0, 0, 0, 0, 0, "", "", "fixture", "access denied") }).Contains("access denied"), "接收器访问被拒绝与未连接区分显示");
        var packet = NativeLogitech.Packet(1, 7, 1);
        Require(packet.Length == 20 && packet.Take(4).SequenceEqual(new byte[] { 0x11, 1, 7, 0x1D }), "HID++ 查询帧与原版一致");
        Require(NativeLogitech.Matches(packet, packet) && !NativeLogitech.Matches(new byte[] { 0x10, 1, 7, 0x1D }, packet), "HID++ 回应同时匹配类型、槽位、功能及软件 ID");
        Require(!NativeLogitech.Matches(new byte[] { 0x11, 1, 7, 0x1D }, packet), "HID++ 短报告不作为有效回复");
        Require(NativeLogitech.MatchesError(new byte[] { 0x10, 1, 0x8F, 7, 0x1D, 2, 0 }, packet) &&
            !NativeLogitech.MatchesError(new byte[] { 0x10, 1, 0x8F, 8, 0x1D, 2, 0 }, packet) &&
            !NativeLogitech.MatchesError(new byte[] { 0x10, 2, 0x8F, 7, 0x1D, 2, 0 }, packet) &&
            !NativeLogitech.MatchesError(new byte[] { 0x10, 1, 0x8F, 7, 0x1C, 2, 0 }, packet), "HID++ 错误帧按原请求槽位、功能与软件 ID 关联");
        Require(!NativeLogitech.MatchesError(Array.Empty<byte>(), packet) && !NativeLogitech.MatchesError(new byte[] { 0x10, 1, 0x8F, 7, 0x1D, 2 }, packet) &&
            !NativeLogitech.MatchesError(new byte[] { 0x11, 1, 0x8F, 7, 0x1D, 2, 0 }, packet), "空、短及长度不符的错误帧不被当作有效协议错误");
        Require(NativeLogitech.ParseBattery(new byte[] { 0, 0, 0 })?.percent == 0 && NativeLogitech.ParseBattery(new byte[] { 100, 0, 1 })?.percent == 100 && NativeLogitech.ParseBattery(new byte[] { 101, 0, 0 }) == null && NativeLogitech.ParseBattery(new byte[] { 50 }) == null, "电量解析接受 0 和 100，拒绝短帧和越界值");
        Require(NativeLogitech.ParseBattery(new byte[] { 20, 0, 255 }) is { chargeKnown: false, charging: false }, "未知罗技充电代码保留未知状态");
        Require(NativeLogitech.ParseBattery(new byte[] { 20, 0, 4 }) is { chargeKnown: true, charging: true }, "慢速充电代码按充电状态处理");
        var unrelated = new byte[] { 0x10, 1, 0x8F, 8, 0x1D, 2, 0 };
        var valid = (byte[])packet.Clone(); valid[4] = 50;
        var transport = new FakeLogitechTransport(unrelated, valid);
        Require(NativeLogitech.Call(transport, 1, 7, 1)?[0] == 50 && transport.Writes.Count == 1, "无关错误帧被跳过，同次查询可收到正确回复");
        var correctBattery = NativeLogitech.Packet(1, 7, 1); correctBattery[4] = 93;
        var delayedTransport = new FakeLogitechTransport(correctBattery) { InjectStale = true };
        Require(NativeLogitech.Call(delayedTransport, 1, 7, 1)?[0] == 93 && delayedTransport.ReadCount == 2,
            "先收到带旧请求标识的 71、再收到当前回复 93 时，仅接受 93");
        bool relevantError = false;
        try { NativeLogitech.Call(new FakeLogitechTransport(new byte[] { 0x10, 1, 0x8F, 7, 0x1D, 2, 0 }), 1, 7, 1); }
        catch (IOException ex) { relevantError = ex.Message.Contains("0x02"); }
        Require(relevantError, "关联协议错误返回明确错误代码");
        Require(NativeLogitech.Call(new FakeLogitechTransport(), 1, 7, 1) == null, "协议超时不产生电量回复");
        Require(NativeLogitech.Call(new FakeLogitechTransport(unrelated), 1, 7, 1) == null &&
            NativeLogitech.Call(new FakeLogitechTransport(new byte[] { 0x10, 1, 0x8F, 7, 0x1D, 2 }), 1, 7, 1) == null,
            "仅收到无关或长度不符的错误帧时按超时处理，不伪造失败归属");
        string scripts = Path.Combine(root, "sources"); Directory.CreateDirectory(scripts);
        File.WriteAllText(Path.Combine(scripts, "battery.js"), "const api_key=\"do-not-export\"; function battery(){return navigator.hid.receiveFeatureReport(9);}");
        Directory.CreateDirectory(Path.Combine(scripts, ".codex")); File.WriteAllText(Path.Combine(scripts, ".codex", "private.js"), "battery private"); File.WriteAllText(Path.Combine(scripts, "auth.json"), "battery private");
        var analysis = NativeAdaptation.Analyze(scripts, false);
        Require(analysis["scanned_files"]!.GetValue<int>() == 1 && analysis["evidence"]!.AsArray().Count > 0, "原生分析提取脚本证据并跳过凭据及 agent 配置");
        Require(!analysis.ToJsonString().Contains("do-not-export") && analysis.ToJsonString().Contains("REDACTED"), "原生分析遮盖片段中的密钥值");
        File.WriteAllBytes(Path.Combine(scripts, "vendor.exe"), new byte[] { 0, 1 });
        Require(NativeAdaptation.Analyze(Path.Combine(scripts, "vendor.exe"), false)["evidence"]!.AsArray().Count > 0, "选择 EXE 仅分析同目录资源，不运行程序");
        string asar = Path.Combine(root, "asar"); Directory.CreateDirectory(asar); byte[] content = Encoding.UTF8.GetBytes("function battery(){return getFeatureReport(9);}");
        byte[] header = Encoding.UTF8.GetBytes(new JsonObject { ["files"] = new JsonObject { ["battery.js"] = new JsonObject { ["size"] = content.Length, ["offset"] = "0" } } }.ToJsonString());
        using (var stream = File.Create(Path.Combine(asar, "app.asar"))) using (var writer = new BinaryWriter(stream)) { writer.Write(4); writer.Write(8 + header.Length); writer.Write(4 + header.Length); writer.Write(header.Length); writer.Write(header); writer.Write(content); }
        var archive = NativeAdaptation.Analyze(asar, false);
        Require(archive["evidence"]!.AsArray().Count > 0 && !File.Exists(Path.Combine(asar, "battery.js")), "ASAR 原生只读分析，不提取或执行内容");
        string workspace = Path.Combine(root, "workspace ' 空格"); Directory.CreateDirectory(workspace); File.WriteAllText(Path.Combine(workspace, "AGENTS.md"), "unchanged");
        var export = NativeAdaptation.Export(analysis, workspace, "codex", "1234:5678"); string bundle = export["bundle"]!.GetValue<string>();
        Require(File.Exists(Path.Combine(bundle, "TASK.md")) && File.Exists(Path.Combine(bundle, "adapter.schema.json")) && File.ReadAllText(Path.Combine(workspace, "AGENTS.md")) == "unchanged", "任务包独立生成，保留工作区规则");
        Require(!export["command"]!.GetValue<string>().Contains("python") && export["command"]!.GetValue<string>().Contains("--adapter-tool run"), "一行命令通过本机 EXE 运行，无 Python");
        var report = NativeAdapters.Load(Path.Combine(bundle, "analysis.json")); string sourceId = report["evidence"]![0]!["source_id"]!.GetValue<string>(); d["evidence"]![0]!["source_id"] = sourceId;
        Require(NativeAdaptation.ExtractCandidate("```json\n" + d.ToJsonString() + "\n```", report)["kind"]!.GetValue<string>() == "hid_feature", "从 agent 文本提取并校验候选 JSON");
        d["device"]!["pid"] = "9999"; Reject(() => NativeAdaptation.ExtractCandidate(d.ToJsonString(), report), "Agent 结果必须匹配选定设备");
        string shimFolder = Path.Combine(root, "shim"); Directory.CreateDirectory(shimFolder); File.WriteAllText(Path.Combine(shimFolder, "cli.js"), "fixture"); File.WriteAllText(Path.Combine(shimFolder, "node.exe"), "fixture");
        string shim = Path.Combine(shimFolder, "agent.cmd"); File.WriteAllText(shim, "@\"%dp0%\\node.exe\" \"%dp0%\\cli.js\" %*");
        var command = NativeAdaptation.ResolveLauncher(new() { shim, "$(keep literal)" });
        Require(command[0].EndsWith("node.exe") && command[1].EndsWith("cli.js") && command[2] == "$(keep literal)", "npm shim 直接解析 Node 入口，不使用 shell");
        return checks;
    }
    sealed class FakeLogitechTransport : ILogitechTransport
    {
        readonly Queue<byte[]> responses;
        bool written;
        public bool InjectStale { get; init; }
        public int ReadCount { get; private set; }
        public List<byte[]> Writes { get; } = new();
        public FakeLogitechTransport(params byte[][] replies) => responses = new(replies);
        public byte[]? Read(int timeout = 100)
        {
            if (!written || responses.Count == 0) return null;
            ReadCount++; return responses.Dequeue();
        }
        public void Write(byte[] report)
        {
            written = true; Writes.Add(report);
            // Fixtures use 0xD as the matching request ID; preserve deliberately unrelated IDs.
            foreach (var reply in responses)
            {
                int offset = reply.Length > 2 && reply[2] is 0x8F or 0xFF ? 4 : 3;
                if (reply.Length > offset && (reply[offset] & 15) == 13)
                    reply[offset] = (byte)((reply[offset] & 0xF0) | (report[3] & 15));
            }
            if (InjectStale)
            {
                var pending = responses.ToArray(); responses.Clear();
                var stale = (byte[])report.Clone(); stale[3] = (byte)((report[3] & 0xF0) | (1 + (report[3] & 15) % 15)); stale[4] = 71;
                responses.Enqueue(stale); foreach (var reply in pending) responses.Enqueue(reply);
            }
        }
        public void Dispose() { }
    }
    sealed class RecordingLogitechTransport : ILogitechTransport
    {
        byte[]? reply;
        public List<int> Slots { get; } = new();
        public List<int> RequestIds { get; } = new();
        public bool WrongFeature { get; init; }
        public byte[]? Read(int timeout = 100) { var r = reply; reply = null; return r; }
        public void Write(byte[] request)
        {
            Slots.Add(request[1]); RequestIds.Add(request[3] & 15); reply = (byte[])request.Clone();
            reply[4] = request[2] == 0 ? (byte)(request[4] == 0x10 && request[5] == 0x04 ? 7 : request[4] == 0 && request[5] == 1 ? 1 : 0) : (byte)66;
            if (request[2] != 0) { reply[5] = 8; reply[6] = 0; }
            if (request[2] == 1) { reply[4] = WrongFeature ? (byte)0 : (byte)0x10; reply[5] = WrongFeature ? (byte)5 : (byte)4; }
        }
        public void Dispose() { }
    }
    sealed class FakeAdapterTransport : IAdapterTransport
    {
        public byte[]? Read(int timeout = 100) => null;
        public byte[] Feature(int id, int length) => new byte[] { 9, 0, 55, 0 };
        public void Dispose() { }
    }
}
