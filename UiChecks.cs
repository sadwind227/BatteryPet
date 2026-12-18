// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sadwind227
using System.Drawing.Imaging;
using System.Text.Json;
using System.Text;

namespace BatteryPet;

static class UiChecks
{
    public static void Run()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "ui-check"); Directory.CreateDirectory(folder);
        var checks = new List<string>();
        void Require(bool condition, string label) { if (!condition) throw new Exception(label); checks.Add(label); }
        try
        {
            ReleaseUpdateChecks.Run(folder, Require);
            checks.AddRange(NativeChecks.Run(folder));
            checks.AddRange(ProcessChecks.Run());
            checks.AddRange(BluetoothChecks.Run());
            checks.AddRange(EdgeChecks.Run(folder));
            var gesture = new PetInteraction();
            Require(!gesture.BubbleVisible(0), "启动不显示电量气泡");
            var desktop = new Rectangle(0, 0, 1920, 1040); var petSize = new Size(360, 270);
            Require(PetBounds.Constrain(new(-500, -500), petSize, desktop) == new Point(0, 0), "拖动不能越过桌面左上边界");
            Require(PetBounds.Constrain(new(2000, 1200), petSize, desktop) == new Point(1560, 770), "拖动不能越过右下边界或进入任务栏");
            Require(PetBounds.Constrain(new(400, 300), petSize, desktop) == new Point(400, 300), "桌面内部拖动位置不改变");
            Require(PetBounds.Constrain(new(-2000, 900), petSize, new(-1920, 0, 1920, 1040)) == new Point(-1920, 770), "副屏负坐标边界正确限制");
            Require(PetBounds.Constrain(new(200, 200), new(2000, 1200), desktop) == Point.Empty, "超大角色限制在工作区起点而不抛异常");
            gesture.Down(new(100, 100)); gesture.Move(new(102, 101), 4);
            Require(gesture.Up(1, 6), "容许微小手抖，仍判定为点击");
            Require(gesture.BubbleVisible(6.99) && !gesture.BubbleVisible(7), "电量气泡到期自动收起");
            gesture.Down(new(100, 100)); Require(gesture.Move(new(120, 100), 4), "越过阈值进入拖动");
            Require(!gesture.Up(2, 6) && !gesture.BubbleVisible(2), "拖动松手不显示电量");
            gesture.Down(new(100, 100)); gesture.Cancel(); Require(!gesture.Up(3, 6), "失去鼠标捕获后不误触点击");
            gesture.Down(new(100, 100)); gesture.Up(10, 3); gesture.Dismiss(); Require(!gesture.BubbleVisible(10), "隐藏/手动关闭后气泡消失");
            var prefs = new Preferences(); var json = JsonSerializer.Serialize(new Preferences { PetSize = 150, PetTheme = "暮光紫", BubbleSeconds = 9, PetAnimate = false, RefreshSeconds = 120 });
            var listPrefs = new Preferences();
            var offline = new DeviceView("bt", "旧蓝牙", 70, false, false, DateTime.Now, false, new(), "蓝牙");
            var online = offline with { Id = "online", Fresh = true, Settings = new() };
            var mouse = offline with { Id = "mouse", Connection = "2.4G", Settings = new() };
            var listed = new List<DeviceView> { offline, online, mouse };
            Require(DeviceListPolicy.Hidden(offline, listPrefs) && !DeviceListPolicy.Hidden(online, listPrefs) && !DeviceListPolicy.Hidden(mouse, listPrefs), "自动隐藏只针对未确认在线蓝牙，连接恢复后自动出现");
            listPrefs.HideInactiveBluetooth = false; offline.Settings.Hidden = true;
            Require(DeviceListPolicy.Hidden(offline, listPrefs), "关闭自动隐藏仍保留手动隐藏");
            offline.Settings.Hidden = false;
            Require(!DeviceListPolicy.Hidden(offline, listPrefs), "手动恢复设备不改变托盘及提醒设置");
            DeviceListPolicy.Move(listPrefs, listed, "mouse", 1);
            Require(DeviceListPolicy.Ordered(listed, listPrefs).Select(d => d.Id).SequenceEqual(new[] { "mouse", "bt", "online" }), "置顶保留其余设备相对顺序");
            DeviceListPolicy.Move(listPrefs, listed, "mouse", 3);
            Require(DeviceListPolicy.Ordered(listed, listPrefs).Last().Id == "mouse", "输入序号及拖动共用移动逻辑，支持向后移动");
            listPrefs.Devices["bt"] = new() { Hidden = true };
            var listRestored = JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(listPrefs))!;
            Require(listRestored.Devices["bt"].Hidden && !listRestored.HideInactiveBluetooth && listRestored.DeviceOrder.SequenceEqual(listPrefs.DeviceOrder), "隐藏偏好和设备顺序可保存并恢复");
            var restored = JsonSerializer.Deserialize<Preferences>(json)!;
            Require(restored.PetSize == 150 && restored.PetTheme == "暮光紫" && restored.BubbleSeconds == 9 && !restored.PetAnimate, "外观与气泡设置序列化恢复");
            Require(restored.RefreshSeconds == 120, "自动刷新间隔序列化恢复");
            var old = JsonSerializer.Deserialize<Preferences>("{\"Pet\":true,\"Devices\":{}}")!;
            Require(old.PetSize == 100 && old.BubbleSeconds == 6 && old.RefreshSeconds == 60, "旧版配置获得兼容默认值");
            Require(!old.AutoStart && !old.SilentStart && !old.ClickSoundEnabled && old.PetImagePath == "", "新增启动与素材设置默认关闭且兼容旧配置");
            var quiet = StartupPolicy.Resolve(new() { SilentStart = true, Pet = true }, false, false);
            Require(!quiet.ShowPanel && !quiet.ShowPet, "静默启动只驻留托盘，不显示面板或桌宠");
            var normal = StartupPolicy.Resolve(new() { Pet = true }, false, false);
            Require(normal.ShowPanel && normal.ShowPet, "普通启动显示面板并遵循桌宠偏好");
            Require(!StartupPolicy.Resolve(new(), true, false).ShowPet, "命令行静默启动覆盖显示偏好");
            var fakeStartup = new MemoryStartupStore();
            StartupRegistration.SetEnabled(true, fakeStartup);
            Require(StartupRegistration.IsEnabled(fakeStartup) && fakeStartup.Value!.EndsWith("\" --autostart"), "开机启动保存带引号的程序路径与自启动参数");
            StartupRegistration.SetEnabled(false, fakeStartup);
            Require(!StartupRegistration.IsEnabled(fakeStartup), "取消开机启动仅移除本程序项（内存存储验证）");
            Require(StartupRegistration.Command(@"C:\Program Files\电量桌宠\BatteryPet.exe") == "\"C:\\Program Files\\电量桌宠\\BatteryPet.exe\" --autostart", "启动命令正确处理中文和空格");

            string fixtures = Path.Combine(folder, "fixtures"); Directory.CreateDirectory(fixtures);
            string original = Path.Combine(fixtures, "original.png");
            using (var picture = new Bitmap(80, 40)) { using var g = Graphics.FromImage(picture); g.Clear(Color.Coral); picture.Save(original, ImageFormat.Png); }
            string imported = AssetStore.ImportImage(original, fixtures); File.Delete(original);
            using (var picture = PetImage.Load(imported))
                Require(picture.Size == new Size(80, 40), "导入图片复制保存，原文件删除后仍可读取");
            string transparent = Path.Combine(fixtures, "transparent.png"); using (var picture = new Bitmap(8, 8)) picture.Save(transparent, ImageFormat.Png);
            bool rejected = false; try { AssetStore.ImportImage(transparent, fixtures); } catch (InvalidDataException) { rejected = true; }
            Require(rejected, "完全透明的桌宠图片被拒绝");
            string bad = Path.Combine(fixtures, "bad.png"); File.WriteAllText(bad, "not an image");
            rejected = false; try { AssetStore.ImportImage(bad, fixtures); } catch { rejected = true; }
            Require(rejected, "损坏图片不覆盖现有角色");
            byte[] gifBytes = Convert.FromHexString("47494638396101000100800000FFFFFFE0404021FF0B4E45545343415045322E30030100000021F904040A0000002C000000000100010000020244010021F904040A0000002C00000000010001000002024C01003B");
            using (var gif = new PetImage(gifBytes))
            using (var image = new Bitmap(40, 40))
            using (var g = Graphics.FromImage(image))
            {
                gif.Draw(g, new(0, 0, 40, 40), 0, true); int first = image.GetPixel(20, 20).ToArgb();
                g.Clear(Color.Transparent); gif.Draw(g, new(0, 0, 40, 40), .12, true); int second = image.GetPixel(20, 20).ToArgb();
                g.Clear(Color.Transparent); gif.Draw(g, new(0, 0, 40, 40), .12, false); int paused = image.GetPixel(20, 20).ToArgb();
                Require(gif.Frames == 2 && first != second && paused == first, "GIF 按帧时长播放，关闭动画时显示首帧");
                var envelope = gif.GetVisibleBounds(image.Size, true);
                foreach (double time in new[] { 0.0, .12, .5, 1.0 })
                {
                    g.Clear(Color.Transparent); gif.Draw(g, new(0, 0, 40, 40), time, true);
                    Require(envelope.Contains(VisiblePixels.Measure(image)), "GIF 各帧与呼吸动画位于缓存边界内 " + time);
                }
            }
            string wave = AssetStore.DefaultClick(fixtures); AssetStore.ValidateSound(File.ReadAllBytes(wave), ".wav");
            Require(File.Exists(AssetStore.ImportSound(wave, fixtures)), "默认点击音是可独立导入的 WAV 文件");
            rejected = false; try { AssetStore.ValidateSound(Encoding.UTF8.GetBytes("invalid"), ".mp3"); } catch (InvalidDataException) { rejected = true; }
            Require(rejected, "非法音频文件被拒绝");
            using (var audio = new ClickAudio())
            {
                Require(audio.Validate(wave) == null, "Windows 音频引擎可打开默认 WAV（不播放）");
                Require(audio.Validate(Path.Combine(fixtures, "missing.wav")) != null, "音频丢失返回错误，不影响桌宠运行");
            }

            using var sheet = new Bitmap(960, 360); using (var g = Graphics.FromImage(sheet))
            {
                g.Clear(Ui.Background);
                foreach (var item in SeaTheme.Names.Select((theme, i) => (theme, i)))
                {
                    PetRenderer.Draw(g, new(item.i * 320 + 40, 15, 240, 180), item.theme, 1, false, false, 0, PointF.Empty);
                    PetRenderer.Draw(g, new(item.i * 320 + 40, 180, 240, 180), item.theme, 1, true, false, .8, PointF.Empty);
                }
            }
            sheet.Save(Path.Combine(folder, "角色配色.png"), ImageFormat.Png);
            using (var bubble = new BatteryBubble(() => new("G502 X LIGHTSPEED", 86, true, false, false, "更新于 12:00:00", true)))
            using (var bitmap = bubble.RenderBitmap())
            {
                Require(bitmap.GetPixel(0, 0).A == 0 && bitmap.GetPixel(30, 30).A > 0, "气泡外侧透明，内部可见");
                bitmap.Save(Path.Combine(folder, "点击电量气泡.png"), ImageFormat.Png);
            }
            int refreshApplied = 0;
            using var form = new DashboardForm(prefs, () => { }, () => { }, () => { }, () => refreshApplied++, _ => { }, (_, _) => { }, enabled => prefs.AutoStart = enabled);
            form.ShowInTaskbar = false; form.StartPosition = FormStartPosition.Manual; form.Location = new(-10000, -10000);
            form.SetDevices(new() { new("test", "G502 X LIGHTSPEED", 86, true, false, DateTime.Today.AddHours(12), true, new()) }, "界面验证 · 示例数据", false, true);
            form.Show(); Application.DoEvents();
            using (var bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(folder, "设备面板.png"), ImageFormat.Png);
            }
            var controls = Descendants(form).ToList();
            var deviceCard = controls.OfType<DeviceCard>().Single();
            var hideButton = Descendants(deviceCard).OfType<Button>().Single(b => b.Text == "隐藏设备");
            Control bounded = hideButton;
            bool fullyVisible = true;
            while (bounded.Parent != null && bounded != deviceCard)
            {
                fullyVisible &= bounded.Bottom <= bounded.Parent.ClientSize.Height && bounded.Right <= bounded.Parent.ClientSize.Width;
                bounded = bounded.Parent;
            }
            Require(fullyVisible, "设备卡片底部操作按钮完整位于父容器内");
            var offlineSwitch = controls.OfType<CheckBox>().Single(c => c.Text == "显示不在线的蓝牙设备");
            Require(!offlineSwitch.Checked, "不在线蓝牙默认不显示");
            offlineSwitch.Checked = true;
            Require(!prefs.HideInactiveBluetooth, "显示不在线蓝牙开关正确反转旧配置逻辑");
            offlineSwitch.Checked = false;
            controls.OfType<Button>().Single(b => b.Text == "隐藏设备").PerformClick();
            Require(!deviceCard.Visible, "点击隐藏立即移除设备卡片");
            var reveal = controls.OfType<CheckBox>().Single(c => c.Text == "查看隐藏设备"); reveal.Checked = true;
            Require(deviceCard.Visible, "查看隐藏设备可找回手动隐藏卡片");
            Descendants(deviceCard).OfType<Button>().Single(b => b.Text == "恢复显示").PerformClick(); reveal.Checked = false;
            Require(deviceCard.Visible, "恢复显示后退出隐藏视图仍可见");
            ((Button)controls.Single(c => c is SeaButton && c.Text == "桌宠外观")).PerformClick(); Application.DoEvents();
            using (var bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(folder, "桌宠外观.png"), ImageFormat.Png);
            }
            var slider = controls.OfType<TrackBar>().Single(); slider.Value = 180;
            Require(prefs.PetSize == 180, "大小滑块写入真实设置");
            var combo = controls.OfType<ComboBox>().Single(c => c.Items.Contains("暮光紫")); combo.SelectedItem = "暮光紫";
            Require(prefs.PetTheme == "暮光紫", "配色选择写入真实设置");
            var refresh = controls.OfType<Button>().Single(c => c.Text == "刷新电量");
            Require(refresh.Bounds.Right <= refresh.Parent!.ClientSize.Width, "刷新按钮位于可见边界内");
            ((Button)controls.Single(c => c is SeaButton && c.Text == "启动与素材")).PerformClick(); Application.DoEvents();
            using (var bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(folder, "启动与素材.png"), ImageFormat.Png);
            }
            var resourcePage = controls.OfType<SettingsPage>().Single();
            var automatic = controls.OfType<CheckBox>().Single(c => c.Text == "自动下载安装包，手动安装");
            var checkUpdates = controls.OfType<CheckBox>().Single(c => c.Text == "启动时及每 6 小时检查更新");
            automatic.Checked = true; checkUpdates.Checked = false;
            Require(!automatic.Enabled && !prefs.CheckUpdates && prefs.DownloadUpdates, "暂停自动检查时禁用下载开关并记住选择");
            checkUpdates.Checked = true; automatic.Checked = false;
            prefs.CheckUpdates = false; prefs.DownloadUpdates = true; resourcePage.Sync();
            Require(!checkUpdates.Checked && automatic.Checked && !automatic.Enabled, "SettingsPage.Sync 同步更新开关状态");
            prefs.CheckUpdates = true; prefs.DownloadUpdates = false; resourcePage.Sync();
            var refreshSeconds = Descendants(resourcePage).OfType<NumericUpDown>().Single();
            Require(!refreshSeconds.Parent!.Controls.OfType<Label>().Any(label => label.Bounds.IntersectsWith(refreshSeconds.Bounds)), "刷新间隔数字输入框不被文字标签遮挡");
            refreshSeconds.Value = 120;
            Require(prefs.RefreshSeconds == 120 && refreshApplied == 1, "刷新间隔变更写入偏好并立即通知计时器");
            resourcePage.AutoScrollPosition = new(0, resourcePage.VerticalScroll.Maximum); Application.DoEvents();
            using (var bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(folder, "点击音效设置.png"), ImageFormat.Png);
            }
            resourcePage.AutoScrollPosition = Point.Empty;
            var quietSwitch = controls.OfType<CheckBox>().Single(c => c.Text == "静默启动：仅驻留托盘"); quietSwitch.Checked = true;
            Require(prefs.SilentStart, "静默开关写入真实偏好");
            var autoSwitch = controls.OfType<CheckBox>().Single(c => c.Text == "登录 Windows 时自动启动"); autoSwitch.Checked = true;
            Require(prefs.AutoStart, "开机启动控件调用注册回调，测试不更改系统启动项");
            var audioSwitch = controls.OfType<CheckBox>().Single(c => c.Text == "启用桌宠点击音效"); audioSwitch.Checked = true;
            Require(prefs.ClickSoundEnabled, "点击音效开关写入真实偏好");
            ((Button)controls.Single(c => c is SeaButton && c.Text == "设备适配")).PerformClick(); Application.DoEvents();
            using (var bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(folder, "设备适配.png"), ImageFormat.Png);
            }
            var adaptation = controls.OfType<AdaptationPage>().Single();
            Require(adaptation.Visible, "设备适配页可从主导航打开");
            var progress = Descendants(adaptation).OfType<Label>().Single(l => l.Name == "adaptationProgress");
            Require(progress.Text.Contains("第 1/5 步") && progress.Text.Contains("▶") && progress.Text.Contains("启用适配"), "适配页显示 1–5 步操作进度并标出当前步骤");
            var next = Descendants(adaptation).OfType<Label>().Single(l => l.Name == "adaptationNextStep");
            Require(next.Text.StartsWith("下一步：") && next.Text.Length > 6, "适配页显示下一步操作提示");
            Require(Descendants(adaptation).OfType<Button>().Any(b => b.Text == "打开适配说明文档") && Descendants(adaptation).OfType<Button>().Any(b => b.Text == "清空本页"), "适配页提供说明文档入口与清空本页");
            Require(controls.OfType<Button>().Single(b => b.Text == "选择程序…").Parent != controls.OfType<Button>().Single(b => b.Text == "分析所选程序").Parent, "选择位置与分析操作分行呈现");
            Require(controls.OfType<Button>().Any(b => b.Text == "分析所选程序") && controls.OfType<Button>().Any(b => b.Text == "导出适配任务"), "适配页提供程序分析与 agent 任务导出入口");
            Button WizardButton(string label) => Descendants(adaptation).OfType<Button>().Single(b => b.Text == label);
            void CaptureWizard(string file)
            {
                Application.DoEvents();
                using var image = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(image, new Rectangle(Point.Empty,image.Size));
                image.Save(Path.Combine(folder,file + ".png"), ImageFormat.Png);
            }
            JsonElement Analysis(bool found) => JsonSerializer.SerializeToElement(new {
                devices = new[] { new { vid="1234", pid="5678", name="示例鼠标" } }, scanned_files=1, device_error="",
                warnings = Array.Empty<string>(), summary="未找到线索", evidence = found ?
                    new[] { new { source_id="ev-1", file="demo.js", line=2, excerpt="示例电量字段" } } : []
            });
            JsonElement Candidate(string kind, int n, bool active = false, string id = "1234:5678") => JsonSerializer.SerializeToElement(new {
                target=id, name="示例鼠标", fingerprint="fixture", kind, enabled=active, verified=n>=2,
                distinct_values=n, matched_values=new[]{81,79}.Take(n), message="当前设备需要额外查询命令"
            });
            Require(!WizardButton("启用已验证适配").Visible && WizardButton("导入候选…").Visible, "首屏直接导入候选，隐藏后续操作");
            adaptation.PresentAnalysis(Analysis(false));
            Require(!WizardButton("选择目标设备").Enabled && next.Text.Contains("重新分析"), "无证据时引导换目录，不导出无效任务");
            adaptation.PresentAnalysis(Analysis(true));
            WizardButton("选择目标设备").PerformClick();
            var targetBox = Descendants(adaptation).OfType<TextBox>().Single(t => t.PlaceholderText=="VID:PID");
            Require(targetBox.Visible && targetBox.TextLength==0 && !WizardButton("导出适配任务").Enabled, "无默认设备，未确认目标时不能导出");
            targetBox.Text = "1234:5678";
            CaptureWizard("适配任务");
            bool mismatch = false;
            try { adaptation.PresentCandidate("candidate.json",Candidate("hid_input",0,id:"AAAA:5555")); }
            catch (InvalidDataException) { mismatch = true; }
            Require(mismatch && targetBox.Visible, "目标不符保留原步骤");
            adaptation.PresentCandidate("candidate.json",Candidate("unsupported",0));
            Require(!WizardButton("只读试读").Enabled && !WizardButton("启用已验证适配").Enabled, "不支持的候选不能试读或启用");
            adaptation.PresentCandidate("candidate.json",Candidate("hid_feature",0));
            var reference = Descendants(adaptation).OfType<TextBox>().Single(t=>t.Name=="referencePercent");
            var record = WizardButton("试读并记录对照");
            Require(reference.TextLength==0 && !record.Enabled && next.Text.Contains("首次"), "首次验证不预填电量");
            reference.Text="101"; Require(!record.Enabled, "拒绝越界对照电量");
            reference.Text="0"; Require(record.Enabled, "允许明确填写零电量");
            adaptation.PresentCandidate("candidate.json",Candidate("hid_feature",1));
            Require(next.Text.Contains("第二次") && !record.Enabled && !WizardButton("启用已验证适配").Enabled, "恢复第一条对照后等待新数值");
            CaptureWizard("适配验证");
            Require(AdaptationPage.CompareResult(20,null,0,0).Contains("未记录") &&
                AdaptationPage.CompareResult(20,30,0,0).Contains("不一致") &&
                AdaptationPage.CompareResult(20,20,1,1).Contains("重复"), "区分仅试读、对照失败和重复值");
            adaptation.PresentCandidate("candidate.json",Candidate("hid_feature",2));
            Require(WizardButton("启用已验证适配").Enabled && !WizardButton("禁用此扩展").Enabled, "两次不同对照解锁启用");
            adaptation.PresentCandidate("candidate.json",Candidate("hid_feature",2,true));
            Require(!WizardButton("启用已验证适配").Enabled && WizardButton("禁用此扩展").Enabled, "已启用扩展仅允许禁用");
            WizardButton("清空本页").PerformClick();
            Require(progress.Text.Contains("第 1/5 步") && targetBox.TextLength==0 && !record.Enabled, "清空恢复首屏且不沿用目标");

            string sample = Path.Combine(AppContext.BaseDirectory, "Examples", "CustomPet", "batterypet-pet.png");
            Require(!File.Exists(sample) || File.Exists(Path.Combine(Path.GetDirectoryName(sample)!, "SOURCE.md")), "可选示例角色存在时须随附来源说明");
            if (!File.Exists(sample))
                Require(!controls.OfType<Button>().Any(c => c.Text == "使用随附角色"), "未附带角色图片时隐藏示例按钮");
            prefs.PetImagePath = sample; prefs.PetSize = 100; form.SyncAppearance();
            ((Button)controls.Single(c => c is SeaButton && c.Text == "桌宠外观")).PerformClick(); Application.DoEvents();
            using (var bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(folder, "导入角色预览.png"), ImageFormat.Png);
            }
            controls.OfType<Button>().Single(b => b.Text == "关于与版本").PerformClick(); Application.DoEvents();
            var about = Descendants(form).OfType<AboutPage>().Single();
            var directory = Descendants(about).OfType<ComboBox>().Single();
            Require(about.Visible && directory.Items.Count == 18 && directory.Items[0]?.ToString()?.StartsWith("v0.9.1") == true, "关于页列出从 0.1.0 到当前的 18 个历史版本");
            var github = Descendants(about).OfType<LinkLabel>().Single(l => l.Name == "githubLink");
            Require(github.Text.Contains("https://github.com/sadwind227/BatteryPet") && github.LinkArea.Length > 0 && about.Visible, "关于页显示可点击的 GitHub 项目地址");
            directory.SelectedIndex = directory.Items.Count - 1;
            Require(Descendants(about).OfType<RichTextBox>().Single().Text.Contains("G502"), "选择早期版本显示对应更新记录");
            var detailsBox = Descendants(about).OfType<RichTextBox>().Single();
            void Section(string title) { Descendants(about).OfType<Button>().Single(b => b.Text == title).PerformClick(); Application.DoEvents(); }
            Require(Descendants(about).Any(c => c.Name == "copyright" && c.Text.Contains("2026 sadwind227")), "版权信息与项目署名一致");
            Section("项目致谢");
            Require(!directory.Visible && detailsBox.Text.Contains("Voltide") && detailsBox.Text.Contains("FerrisPulse"), "致谢页列出设备协议参考项目");
            CaptureWizard("项目致谢");
            Section("MIT 许可证");
            Require(detailsBox.Text.Contains("Permission is hereby granted") && detailsBox.Text.Contains("2026 sadwind227"), "离线显示 MIT 原文与署名");
            Section("第三方声明");
            Require(detailsBox.Text.Contains("示例") && detailsBox.Text.Contains("OpenRazer") && detailsBox.Text.Contains(".NET"), "第三方声明涵盖素材、协议参考和运行库");
            Section("版本记录");
            Require(directory.Visible && detailsBox.Text.Contains("G502"), "返回版本记录保留所选版本");
            directory.SelectedIndex = 0;
            using (var bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(folder, "关于与版本.png"), ImageFormat.Png);
            }
            form.Close();
            using (var pet = new PetWindow(new(), () => new("测试鼠标", 86, true, false, false, "测试", true), () => { }, () => { }, () => { }, () => { }, () => { }))
            {
                _ = pet.Handle; pet.Present();
                Require(pet.LastPresentSucceeded, "Windows 原生透明图层提交成功");
                using var image = pet.RenderBitmap();
                Require(image.GetPixel(0, 0).A == 0, "原生桌宠图层四角透明");
                Require(image.GetPixel(image.Width / 2, image.Height / 2).A > 0, "原生桌宠图层身体可见");
            }
            using (var pet = new PetWindow(new() { PetImagePath = Path.Combine(fixtures, "missing.png") }, () => new("测试", 86, true, false, false, "", true), () => { }, () => { }, () => { }, () => { }, () => { }))
            {
                Require(pet.ResourceWarning.Length > 0, "自定义图片丢失时回退内置角色");
            }
            using (var pet = new PetWindow(new() { PetAnimate = false }, () => new("测试", 86, true, false, false, "", true), () => { }, () => { }, () => { }, () => { }, () => { }))
            {
                _ = pet.Handle; pet.Show(); Application.DoEvents();
                Require(!pet.AnimationTimerRunning, "关闭动画后空闲时不空转动画计时器");
                pet.DataChanged();
                Require(pet.BubblePresentCount == 0, "气泡未显示时数据变化不重绘气泡");
            }
            using (var pet = new PetWindow(new() { PetImagePath = imported }, () => new("测试", 86, true, false, false, "", true), () => { }, () => { }, () => { }, () => { }, () => { }))
            {
                _ = pet.Handle; pet.Present(); using var image = pet.RenderBitmap();
                Require(pet.LastPresentSucceeded && image.GetPixel(image.Width / 2, image.Height / 2).R > 200 && image.GetPixel(0, 0).A == 0, "导入图片实际呈现在原生透明图层中");
            }
            File.WriteAllText(Path.Combine(folder, "结果.txt"), string.Join(Environment.NewLine, checks.Select(x => "PASS · " + x)));
        }
        catch (Exception e) { File.WriteAllText(Path.Combine(folder, "结果.txt"), string.Join(Environment.NewLine, checks) + "\nFAIL: " + e); }
    }
    sealed class MemoryStartupStore : IStartupStore
    {
        public string? Value;
        public string? Read() => Value;
        public void Write(string value) => Value = value;
        public void Remove() => Value = null;
    }
    static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls) { yield return child; foreach (var descendant in Descendants(child)) yield return descendant; }
    }
}

