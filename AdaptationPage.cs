// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sadwind227
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace BatteryPet;

sealed record InstalledProgram(string Name, string Publisher, string Version, string Directory)
{
    public override string ToString() => Name + (string.IsNullOrEmpty(Version) ? "" : " · " + Version);
}
static class ProgramDiscovery
{
    public static List<InstalledProgram> Discover()
    {
        var found = new List<InstalledProgram>();
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var uninstall = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall == null) continue;
                foreach (var id in uninstall.GetSubKeyNames().Take(2000))
                {
                    try
                    {
                        using var entry = uninstall.OpenSubKey(id);
                        string name = entry?.GetValue("DisplayName") as string ?? "";
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        string directory = entry?.GetValue("InstallLocation") as string ?? "";
                        if (string.IsNullOrWhiteSpace(directory))
                        {
                            string icon = entry?.GetValue("DisplayIcon") as string ?? "";
                            string exe = icon.StartsWith('"') ? icon.Split('"').ElementAtOrDefault(1) ?? "" : icon.Split(',')[0];
                            directory = Path.GetDirectoryName(exe) ?? "";
                        }
                        directory = directory.Trim().Trim('"');
                        if (Path.IsPathFullyQualified(directory) && !directory.StartsWith(@"\\") && System.IO.Directory.Exists(directory))
                            found.Add(new(name, entry?.GetValue("Publisher") as string ?? "", entry?.GetValue("DisplayVersion") as string ?? "", directory));
                    }
                    catch { }
                }
            }
            catch { }
        }
        return found.DistinctBy(p => (p.Name.ToUpperInvariant(), p.Directory.ToUpperInvariant())).OrderByDescending(p => new[] { "logitech", "罗技", "razer", "雷蛇", "incott", "mouse", "鼠标" }.Any(k => (p.Name + p.Publisher).Contains(k, StringComparison.OrdinalIgnoreCase))).ThenBy(p => p.Name).ToList();
    }
}

static class AdaptationTool
{
    public static async Task<JsonElement> Run(IEnumerable<string> arguments, CancellationToken cancellationToken = default)
    {
        var result = await NativeProcess.Json(new[] { "--adapter-tool" }.Concat(arguments), TimeSpan.FromSeconds(45), cancellationToken);
        if (result.TryGetProperty("error", out var failed)) throw new IOException(failed.GetString());
        return result;
    }
}

sealed class AdaptationPage : Panel
{
    readonly ComboBox programs = ListBoxFor(390), agents = ListBoxFor(230), deviceTargets = ListBoxFor(430);
    readonly TextBox source = Box(650), workspace = Box(430), command = Box(650), candidate = Box(650);
    readonly TextBox target = new() { Width = 110, MaxLength = 9, PlaceholderText = "VID:PID", CharacterCasing = CharacterCasing.Upper };
    readonly TextBox expected = new() { Width = 85, MaxLength = 3, PlaceholderText = "0–100", Name = "referencePercent" };
    readonly TextBox report = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Width = 650, Height = 108, BackColor = Ui.Card, ForeColor = Ui.Ink };
    readonly Label progress = new() { Name = "adaptationProgress", ForeColor = Ui.AccentDark, Font = Ui.Font(9, FontStyle.Bold), BackColor = Ui.Soft, Padding = new(10, 9, 10, 9) };
    readonly Label nextStep = new() { Name = "adaptationNextStep", ForeColor = Ui.Ink, Font = Ui.Font(10, FontStyle.Bold), Padding = new(3, 7, 3, 6) };
    readonly Label status = new() { Name = "adaptationStatus", ForeColor = Ui.Muted, Font = Ui.Font(9), Padding = new(3, 3, 3, 6) };
    readonly FlowLayoutPanel stack = new() { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Ui.Background };
    readonly Dictionary<Control,int> sections = new();
    readonly Dictionary<Control,int> widths = new();
    readonly List<(SeaButton Button, Func<bool>? Ready)> actions = new();
    readonly CancellationTokenSource lifetime = new();
    readonly SeaButton cancel = new("取消当前操作");
    readonly Label compareHint, summary, verification, taskHint, deviceHint, finalInfo, resultInfo;
    readonly Action showDevices;
    readonly Action refresh;
    CancellationTokenSource? operation;
    int section, stage, count;
    bool busy, verified, enabled, supported, direct;
    JsonElement? analysis;
    string matched = "", exportedBundle = "", fingerprint = "", description = "";
    bool HasEvidence => analysis is JsonElement a && a.GetProperty("evidence").GetArrayLength() > 0;
    bool HasTarget => System.Text.RegularExpressions.Regex.IsMatch(target.Text, @"\A[0-9A-F]{4}:[0-9A-F]{4}\z") && !target.Text.StartsWith("0000:");
    bool HasCommand => command.TextLength > 0;
    static ComboBox ListBoxFor(int width) => new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, DropDownWidth = 530 };
    static TextBox Box(int width) => new() { Width = width, ReadOnly = true, BackColor = Ui.Card, BorderStyle = BorderStyle.FixedSingle };

    public AdaptationPage(Action showDevices, Action refresh)
    {
        this.showDevices = showDevices;
        this.refresh = refresh;
        Dock = DockStyle.Fill; BackColor = Ui.Background; Padding = new(0, 8, 0, 0);
        Controls.Add(stack);
        stack.SuspendLayout();
        Add(progress); Add(nextStep); Add(status);
        cancel.Click += (_, _) => operation?.Cancel();
        Row(cancel);

        section = 1;
        Heading("首次适配");
        Note("连接并唤醒外设，确认厂商客户端能显示电量。如果「设备电量」已能正常刷新，就无需适配。");
        Row(Button("发现已安装程序", FindPrograms, primary: true), Button("选择程序…", PickProgram),
            Button("选择目录…", () => PickDirectory(source)), Button("查看设备电量", showDevices));
        Row(programs);
        Heading("已有候选文件或验证记录");
        Note("已有 candidate.json 可直接导入。记录过对照后，点「继续验证或管理」即可恢复进度。");
        Row(Button("导入候选…", Import), Button("继续验证或管理", Manage));

        section = 2;
        Heading("确认分析位置");
        Row(source);
        Note("只检查客户端资源，不运行程序。请选择安装目录，避开安装包、缓存和卸载程序。");
        Row(Button("分析所选程序", Analyze, () => source.TextLength > 0, true), Button("重新选择", ChooseAgain));
        summary = Note("");
        Row(Button("选择目标设备", () => SetStage(3), () => HasEvidence), Button("导入已有候选", Import));
        Row(report);

        section = 3;
        Heading("选择要适配的外设");
        Row(deviceTargets, target);
        deviceHint = Note("");
        Row(agents, Button("选择工作区…", () => PickDirectory(workspace)));
        agents.Items.AddRange(["Codex CLI", "Claude Code CLI", "DeepSeek Harness CLI", "Hermes CLI", "WorkBuddy（工作区任务）", "其他 agent（工作区任务）"]);
        agents.SelectedIndex = 0;
        workspace.PlaceholderText = "选择已有的工作文件夹，任务会保存到新子目录";
        Row(workspace);
        Row(Button("导出适配任务", Export, () => HasEvidence && HasTarget && workspace.TextLength > 0, true),
            Button("打开任务包", () => Process.Start(new ProcessStartInfo(exportedBundle) { UseShellExecute = true }), () => HasCommand),
            Button("复制命令/指令", CopyCommand, () => HasCommand));
        Row(command);
        taskHint = Note("");
        Row(Button("导入任务结果", LoadResult, () => HasCommand), Button("选择候选文件…", Import), Button("返回分析结果", () => SetStage(2)));

        section = 4;
        resultInfo = Note("");
        Row(candidate);
        verification = Note("");
        Row(Button("只读试读", () => Probe(false), () => supported), Button("换一个候选…", Import));
        compareHint = Note("对照时，请填写厂商软件此刻显示的电量。必须在同一设备和固件上匹配两个不同数值。仅试读不会记录。");
        Row(new Label { Text = "厂商电量 (%)", Width = 105, ForeColor = Ui.Ink, Padding = new(0, 5, 0, 0) },
            expected, Button("试读并记录对照", () => Probe(true), () => supported && !verified && ValidPercent(expected.Text), true));
        Row(Button("返回上一步", () => SetStage(direct ? 1 : 3)), Button("查看启用状态", () => SetStage(5), () => verified || enabled));

        section = 5;
        finalInfo = Note("");
        Note("启用后会加入日常刷新，最多同时启用 4 份。禁用只停止当前扩展采集，保留验证记录，不改变内置支持。");
        Row(Button("启用已验证适配", () => CandidateAction("enable"), () => verified && !enabled, true),
            Button("禁用此扩展", () => CandidateAction("disable"), () => enabled),
            Button("查看设备电量", showDevices), Button("返回试读", () => SetStage(4)));

        section = 0;
        Row(Button("打开适配说明文档", OpenGuide), Button("清空本页", ResetPage));
        programs.SelectedIndexChanged += (_, _) => { if (programs.SelectedItem is InstalledProgram app) ChooseSource(app.Directory); };
        deviceTargets.SelectionChangeCommitted += (_, _) =>
        {
            target.Text = deviceTargets.SelectedIndex > 0 ? deviceTargets.SelectedItem!.ToString()![..9] : "";
        };
        target.TextChanged += (_, _) =>
        {
            if (deviceTargets.SelectedIndex > 0 && !deviceTargets.SelectedItem!.ToString()!.StartsWith(target.Text + " ·")) deviceTargets.SelectedIndex = 0;
            InvalidateTask();
        };
        workspace.TextChanged += (_, _) => InvalidateTask();
        agents.SelectedIndexChanged += (_, _) => InvalidateTask();
        expected.TextChanged += (_, _) => UpdateActions();
        stack.SizeChanged += (_, _) => ResizeRows();
        ResetPage();
        stack.ResumeLayout();
    }

    void Add(Control item)
    {
        sections[item] = section;
        stack.Controls.Add(item);
        if (item is Label label)
        {
            label.Width = 650;
            label.TextChanged += (_, _) => Fit(label);
            Fit(label);
        }
    }
    void Heading(string text) => Add(new Label { Text = text, Font = Ui.Font(11, FontStyle.Bold), ForeColor = Ui.Ink, Padding = new(2, 7, 0, 0) });
    Label Note(string text)
    {
        var label = new Label { Text = text, ForeColor = Ui.Muted, Font = Ui.Font(9), Padding = new(2, 3, 4, 3) };
        Add(label);
        return label;
    }
    static void Fit(Label label) => label.Height = TextRenderer.MeasureText(label.Text, label.Font,
        new Size(Math.Max(100,label.Width - label.Padding.Horizontal), int.MaxValue),
        TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height + label.Padding.Vertical + 6;

    void Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, MaximumSize = new(700, 0), Margin = new(0, 0, 0, 5) };
        foreach (var c in controls) widths[c] = c.Width;
        row.Controls.AddRange(controls); Add(row);
    }
    void ResizeRows()
    {
        int width = Math.Max(260, stack.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 12);
        foreach (var child in sections.Keys)
        {
            if (child is Label label) { label.Width = width; Fit(label); }
            if (child is FlowLayoutPanel row)
            {
                row.MaximumSize = new(width, 0);
                foreach (Control field in row.Controls)
                    if (field is TextBox or ComboBox) field.Width = Math.Min(widths[field] * DeviceDpi / 96, width - 8);
            }
        }
    }

    static readonly string[] steps = ["选客户端", "查线索", "生成候选", "对照验证", "启用适配"];
    void SetStage(int value, string message = "")
    {
        stage = value;
        stack.SuspendLayout();
        stack.AutoScrollPosition = Point.Empty;
        foreach (var (control, step) in sections) control.Visible = step == 0 || step == stage;
        progress.Text = $"第 {stage}/5 步    " + string.Join("   ›   ", steps.Select((label,i) =>
            (i + 1 == stage ? "▶ " : "") + label));
        status.Text = message;
        status.ForeColor = Ui.Muted;
        UpdateActions();
        stack.ResumeLayout();
    }

    internal static bool ValidPercent(string text) => text.Length is > 0 and <= 3 &&
        text.All(char.IsAsciiDigit) && int.TryParse(text, out var value) && value <= 100;

    internal static string CompareResult(int observed, int? reference, int before, int after)
    {
        if (reference == null) return $"试读为 {observed}%，未记录对照。";
        if (observed != reference) return $"试读 {observed}%，厂商显示 {reference}%，不一致。请确认设备和时间，不要照抄试读值。";
        if (after <= before) return $"读数 {observed}% 一致，验证进度未增加。请检查是否重复或换了设备、固件。";
        return $"对照成功，双方均为 {observed}%。";
    }

    void UpdateActions()
    {
        if (stage == 0 || IsDisposed) return;
        foreach (var (button, ready) in actions) button.Enabled = !busy && (ready?.Invoke() ?? true);
        foreach (var c in new Control[] { programs, deviceTargets, agents, target, expected }) c.Enabled = !busy;
        expected.Enabled = !busy && supported && !verified;
        cancel.Parent!.Visible = busy && stage is 1 or 2 or 3 or 4;
        programs.Parent!.Visible = stage == 1 && programs.Items.Count > 0;
        report.Parent!.Visible = stage == 2 && analysis.HasValue;
        summary.Visible = stage == 2 && analysis.HasValue;
        command.Parent!.Visible = stage == 3 && HasCommand;
        workspace.Parent!.Visible = stage == 3 && workspace.TextLength > 0;
        status.Visible = status.Text.Length > 0;
        nextStep.Text = "下一步：" + (stage switch
        {
            1 => programs.Items.Count > 0 ? "从列表选择平时查看电量的程序，或手动选择安装目录。" : "选择厂商客户端，已有候选文件可直接导入。",
            2 when !analysis.HasValue => "核对路径，点击「分析所选程序」。",
            2 when HasEvidence => "查看分析结果，确认后点击「选择目标设备」。",
            2 => "换一个安装目录重新分析，或导入已有可信候选。",
            3 when HasCommand => "检查任务包，再交给所选工具处理。完成后点击「导入任务结果」。",
            3 when !HasTarget => "选择设备，或填写已确认的四位 VID 和 PID，例如 1234:5678。",
            3 when workspace.TextLength == 0 => "选择处理任务的工具和工作区。",
            3 => "点击「导出适配任务」，不会自动运行 AI 工具。",
            4 when !supported => "当前方案不支持只读适配，请更换候选或返回分析。",
            4 when verified || enabled => "已完成对照，可查看启用状态。",
            4 when expected.TextLength > 0 && !ValidPercent(expected.Text) => "请填写 0 到 100 的整数，不需要输入百分号。",
            4 when count == 0 => "填写厂商当前电量，点击「试读并记录对照」完成首次验证。",
            4 => "等电量自然变化，再填写新数值完成第二次对照。",
            5 when enabled && !verified => "验证记录不足，请先禁用并重新对照。",
            5 when enabled => "适配已启用，前往「设备电量」查看刷新结果。",
            _ => "核对设备后，点击「启用已验证适配」。"
        });
        if (stage == 3)
        {
            deviceHint.Text = !HasTarget ? "先确认设备名称与编号，不要猜填。列表为空时，请重新连接设备并返回分析。" :
                BatteryEngine.Catalog.TryGetValue((Convert.ToInt32(target.Text[..4],16), Convert.ToInt32(target.Text[5..],16)), out var profile)
                ? $"内置目录已收录 {profile.Model}。请先到「设备电量」刷新，读不到时再继续。"
                : $"本次目标 {target.Text}。选择独立工作区，不要选厂商安装目录。";
            taskHint.Text = !HasCommand ? "导出只创建本地任务包。提交前请检查分析片段，外部工具可能使用你的账号额度。" :
                agents.SelectedIndex < 4 ? "复制命令到终端运行。完成后会在任务包内生成 candidate.json。" :
                "复制指令到所选工作区的 AI 对话中，要求它把 candidate.json 保存到任务包内。";
        }
        if (stage == 4)
        {
            compareHint.Visible = expected.Parent!.Visible = supported && !verified;
            verification.Text = supported ? $"同一设备与固件已匹配 {Math.Min(count,2)} / 2 个不同电量值  {matched}" : "此候选声明无法通过只读接口获取电量。";
            resultInfo.Text = description;
        }
        if (stage == 5) finalInfo.Text = description + "\r\n对照值：" + matched + (enabled ? "  ·  已启用" : "  ·  已验证，尚未启用");
    }

    SeaButton Button(string text, Action action, Func<bool>? ready = null, bool primary = false) =>
        Button(text, () => { action(); return Task.CompletedTask; }, ready, primary);
    SeaButton Button(string text, Func<Task> action, Func<bool>? ready = null, bool primary = false)
    {
        var button = new SeaButton(text, primary) { Width = Math.Max(126, text.Length * 14 + 24) };
        actions.Add((button,ready));
        button.Click += async (_, _) =>
        {
            if (busy) return;
            busy = true;
            operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            UpdateActions();
            try { await action(); }
            catch (OperationCanceledException) { if (!IsDisposed) status.Text = "本次操作已取消，可重新尝试。"; }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                status.ForeColor = Color.Firebrick;
                status.Text = ex.Message + (stage == 4 && ex is IOException ? " 请核对接口、唤醒设备并确认未被独占。" : "");
                stack.AutoScrollPosition = Point.Empty;
            }
            finally
            {
                operation.Dispose(); operation = null; busy = false;
                if (!IsDisposed) UpdateActions();
            }
        };
        return button;
    }
    void InvalidateTask()
    {
        command.Clear(); exportedBundle = "";
        if (stage == 3) { status.Text = ""; UpdateActions(); }
    }
    void ResetPage()
    {
        programs.Items.Clear(); agents.SelectedIndex = 0;
        source.Clear(); workspace.Clear(); candidate.Clear(); target.Clear(); expected.Clear();
        report.Clear(); deviceTargets.Items.Clear(); analysis = null; InvalidateTask();
        verified = enabled = supported = direct = false;
        count = 0; fingerprint = description = "";
        SetStage(1);
    }
    void ChooseAgain()
    {
        programs.SelectedIndex = -1;
        SetStage(1);
    }
    void ChooseSource(string path)
    {
        source.Text = path; analysis = null; report.Clear(); deviceTargets.Items.Clear();
        target.Clear(); InvalidateTask(); SetStage(2);
    }
    async Task FindPrograms()
    {
        status.Text = "正在读取已安装程序列表…"; status.Visible = true;
        var list = await Task.Run(ProgramDiscovery.Discover, operation!.Token);
        operation.Token.ThrowIfCancellationRequested();
        programs.Items.Clear(); programs.Items.AddRange(list.Cast<object>().ToArray());
        SetStage(1, list.Count == 0 ? "未找到有安装位置的程序，请手动选择。" : $"发现 {list.Count} 项，请选择对应厂商的客户端。");
        if (list.Count > 0) programs.SelectedIndex = -1;
    }
    void CopyCommand()
    {
        Clipboard.SetText(command.Text);
        status.Text = agents.SelectedIndex < 4 ? "命令已复制，请在终端中运行。" : "指令已复制，请粘贴到工作区对话中。";
    }

    void PickProgram()
    {
        using var picker = new OpenFileDialog { Title = "选择要分析的厂商程序", Filter = "厂商程序或资源|*.exe;*.asar;*.js;*.json;*.py|所有文件|*.*", CheckFileExists = true };
        if (picker.ShowDialog(FindForm()) == DialogResult.OK) ChooseSource(picker.FileName);
    }
    void PickDirectory(TextBox box)
    {
        using var picker = new FolderBrowserDialog { Description = box == workspace ? "选择已有 agent 工作区（只创建新的任务子目录）" : "选择厂商程序资源目录", UseDescriptionForTitle = true };
        if (picker.ShowDialog(FindForm()) == DialogResult.OK) { if (box == source) ChooseSource(picker.SelectedPath); else box.Text = picker.SelectedPath; }
    }
    void OpenGuide()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "docs", "DEVICE_ADAPTATION.zh-CN.md");
        if (File.Exists(path)) Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = true, ArgumentList = { path } });
        else status.Text = "说明文档不在当前目录；完整发布包中包含 docs/DEVICE_ADAPTATION.zh-CN.md。";
    }
    async Task Export()
    {
        if (!HasEvidence || !analysis.HasValue || !HasTarget) throw new InvalidDataException("请先分析厂商程序并确认目标设备");
        if (string.IsNullOrEmpty(workspace.Text)) throw new Exception("请选择 agent 工作区目录");
        InvalidateTask();
        string reportPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryPet", "adaptation", "latest-analysis.json");
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!); File.WriteAllText(reportPath, analysis.Value.GetRawText());
        string agent = new[] { "codex", "claude", "dsh", "hermes", "workspace", "workspace" }[Math.Clamp(agents.SelectedIndex, 0, 5)];
        var result = await Tool("export", "--report", reportPath, "--workspace", workspace.Text, "--agent", agent, "--target", target.Text.Trim());
        if (IsDisposed) return;
        exportedBundle = result.GetProperty("bundle").GetString()!;
        command.Text = result.GetProperty(agent == "workspace" ? "workspace_prompt" : "command").GetString();
        SetStage(3, "已创建独立任务包。导出不会自动使用账号或额度。");
    }

    async Task<JsonElement> Tool(params string[] args)
    {
        var token = operation?.Token ?? lifetime.Token;
        var result = await AdaptationTool.Run(args, token);
        token.ThrowIfCancellationRequested();
        return result;
    }
    async Task Analyze()
    {
        ChooseSource(source.Text);
        status.Text = "正在本地只读分析…"; status.Visible = true;
        var result = await Tool("analyze", "--program", source.Text);
        PresentAnalysis(result);
    }
    internal void PresentAnalysis(JsonElement result)
    {
        deviceTargets.Items.Clear();
        analysis = result;
        var list = result.GetProperty("devices").EnumerateArray().Where(d => d.GetProperty("vid").GetString() != "0000")
            .Select(d => $"{d.GetProperty("vid")}:{d.GetProperty("pid")} · {d.GetProperty("name")}").Distinct().Order().ToArray();
        deviceTargets.Items.Add("请选择本次要适配的设备");
        deviceTargets.Items.AddRange(list);
        deviceTargets.SelectedIndex = 0;
        int files = result.GetProperty("scanned_files").GetInt32();
        var evidence = result.GetProperty("evidence");
        summary.Text = $"已检查 {files} 个文件，找到 {evidence.GetArrayLength()} 条线索。"
            + (files == 0 ? "请选择客户端的实际安装目录。" : HasEvidence ? "线索仍需生成候选并验证。" : "原生或加密代码可能无法识别，不能据此生成有效方案。");
        var text = new StringBuilder();
        foreach (var item in result.GetProperty("warnings").EnumerateArray()) text.AppendLine(item.GetString());
        foreach (var item in evidence.EnumerateArray())
            text.AppendLine($"[{item.GetProperty("source_id")}] {item.GetProperty("file")}:{item.GetProperty("line")}\r\n{item.GetProperty("excerpt")}");
        report.Text = text.Length > 0 ? text.ToString() : result.GetProperty("summary").GetString();
        SetStage(2, result.GetProperty("device_error").GetString() ?? "");
    }

    async Task LoadResult()
    {
        string path = Path.Combine(exportedBundle, "candidate.json");
        string stateFile = Path.Combine(exportedBundle, "status.json");
        if (File.Exists(stateFile))
        {
            var job = NativeAdapters.Load(stateFile);
            switch (job["state"]?.ToString())
            {
                case "running": throw new InvalidDataException("任务仍在运行。等待终端显示完成，再导入结果。");
                case "failed": throw new InvalidDataException("任务失败，请打开任务包检查日志，再重新运行。" + job["message"]?.ToString());
                case "cancelled": throw new InvalidDataException("任务已取消，请重新运行后再导入。");
            }
        }
        if (!File.Exists(path)) throw new InvalidDataException("还没有 candidate.json。请确认任务已执行完毕，或手动选择候选文件。");
        await LoadCandidate(path);
    }
    async Task Import()
    {
        using var picker = new OpenFileDialog { Title = "选择可信的候选适配文件", Filter = "适配 JSON|*.json", CheckFileExists = true };
        if (HasCommand) picker.InitialDirectory = exportedBundle;
        if (picker.ShowDialog(FindForm()) == DialogResult.OK) await LoadCandidate(picker.FileName);
    }
    async Task Manage()
    {
        var files = new List<string>();
        var labels = new List<string>();
        var seen = new HashSet<string>();
        foreach (string category in new[] { "enabled", "saved" })
        {
            var folder = Path.Combine(NativeAdapters.Storage, category);
            if (!Directory.Exists(folder)) continue;
            foreach (string file in Directory.EnumerateFiles(folder,"*.json"))
            {
                try
                {
                    var d = NativeAdapters.Validate(NativeAdapters.Load(file));
                    string key = NativeAdapters.Fingerprint(d);
                    if (!seen.Add(key)) continue;
                    string state = category == "enabled" ? "已启用" : "已保存";
                    labels.Add($"{state} · {d["name"]} · {d["device"]!["vid"]}:{d["device"]!["pid"]} · {key[..6]}");
                    files.Add(file);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException) { continue; }
            }
        }
        if (files.Count == 0)
        {
            status.Text = "未找到可用的本地记录。若已有候选，请直接导入原 JSON。";
            return;
        }
        using var dialog = new Form { Text = "继续验证或管理", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new(460,150), AutoScaleMode = AutoScaleMode.Dpi, MinimizeBox = false, MaximizeBox = false, FormBorderStyle = FormBorderStyle.FixedDialog };
        var list = ListBoxFor(410); list.Location = new(20,25);
        list.Items.AddRange(labels.ToArray());
        list.SelectedIndex = 0;
        var ok = new SeaButton("查看适配",true) { Location = new(20,78), DialogResult = DialogResult.OK };
        dialog.Controls.AddRange([list,ok]); dialog.AcceptButton = ok;
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK) await LoadCandidate(files[list.SelectedIndex]);
    }
    async Task LoadCandidate(string path)
    {
        var result = await Tool("check", "--adapter",path);
        PresentCandidate(path,result);
    }
    internal void PresentCandidate(string path, JsonElement result)
    {
        string id = result.GetProperty("target").GetString()!;
        bool fromTask = stage == 3 || (stage == 4 && !direct);
        if (fromTask && HasTarget && target.Text != id)
            throw new InvalidDataException($"候选设备 {id} 与目标 {target.Text} 不同。请更换文件，或清空本页后单独导入。");
        direct = !fromTask;
        candidate.Text = path;
        fingerprint = result.GetProperty("fingerprint").GetString()!;
        string kind = result.GetProperty("kind").GetString()!;
        string method = kind switch { "hid_feature" => "只读查询", "hid_input" => "被动接收", _ => "暂不支持" };
        supported = kind != "unsupported";
        enabled = result.GetProperty("enabled").GetBoolean();
        verified = result.GetProperty("verified").GetBoolean();
        count = result.GetProperty("distinct_values").GetInt32();
        matched = string.Join("、", result.GetProperty("matched_values").EnumerateArray().Select(value => value + "%"));
        description = $"{result.GetProperty("name")}  ·  {id}  ·  {method}";
        expected.Clear();
        SetStage(verified || enabled ? 5 : 4, supported ? "" : (result.GetProperty("message").GetString() ?? "无法适配"));
    }
    async Task Probe(bool record)
    {
        int? reference = record ? int.Parse(expected.Text) : null;
        var args = new List<string> { "probe", "--adapter", candidate.Text, "--fingerprint", fingerprint };
        if (reference.HasValue) { args.Add("--expected"); args.Add(reference.Value.ToString()); }
        status.Text = "正在只读试读…"; status.Visible = true;
        var result = await Tool(args.ToArray());
        int observed = result.GetProperty("reading").GetProperty("percent").GetInt32();
        int before = count;
        count = result.GetProperty("distinct_values").GetInt32();
        matched = string.Join("、", result.GetProperty("matched_values").EnumerateArray().Select(value => value + "%"));
        verified = result.GetProperty("verified").GetBoolean();
        if (record) expected.Clear();
        SetStage(verified && observed == reference ? 5 : 4, CompareResult(observed, reference, before, count));
    }
    async Task CandidateAction(string action)
    {
        bool enable = action == "enable";
        var result = await Tool(action, "--adapter", candidate.Text, "--fingerprint",fingerprint);
        enabled = enable;
        if (result.TryGetProperty("saved", out var saved)) candidate.Text = saved.GetString();
        SetStage(verified || enabled ? 5 : 4, result.GetProperty("message").GetString()!);
        refresh();
    }
    protected override void Dispose(bool disposing) { if (disposing) { lifetime.Cancel(); lifetime.Dispose(); } base.Dispose(disposing); }
}
