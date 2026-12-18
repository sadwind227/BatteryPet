// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sadwind227
namespace BatteryPet;

sealed class SettingsPage : FlowLayoutPanel
{
    readonly Preferences prefs;
    readonly Action apply;
    readonly Action applyRefresh;
    readonly Action<bool>? setAutoStart;
    readonly SeaSwitch autoStart = new("登录 Windows 时自动启动"), silent = new("静默启动：仅驻留托盘"), sound = new("启用桌宠点击音效");
    readonly SeaSwitch checkUpdates = new("启动时及每 6 小时检查更新"), downloadUpdates = new("自动下载安装包，手动安装");
    readonly Label imageLabel, soundLabel;
    readonly NumericUpDown refreshSeconds = new() { Minimum = 30, Maximum = 3600, Increment = 30, Width = 110, BorderStyle = BorderStyle.FixedSingle, ForeColor = Ui.Ink, BackColor = Ui.Card, Font = Ui.Font(11), TextAlign = HorizontalAlignment.Center };
    readonly ClickAudio previewAudio = new();
    readonly List<RoundedPanel> cards = new();
    bool syncing;

    public SettingsPage(Preferences prefs, Action apply, Action applyRefresh, Action<bool>? setAutoStart, Action? checkRelease = null, Action? updatePreferences = null)
    {
        this.prefs = prefs; this.apply = apply; this.applyRefresh = applyRefresh; this.setAutoStart = setAutoStart;
        Dock = DockStyle.Fill; FlowDirection = FlowDirection.TopDown; WrapContents = false; AutoScroll = true; Padding = new(0, 8, 0, 0);
        var start = Card("启动方式", 165);
        autoStart.Location = new(20, 43); autoStart.Width = 300; start.Controls.Add(autoStart);
        silent.Location = new(20, 80); silent.Width = 300; start.Controls.Add(silent);
        start.Controls.Add(Note("静默设置下次启动生效：仅保留托盘，可手动显示桌宠；低电量提醒仍按设置运行。", 20, 121));

        var refreshCard = Card("电量自动刷新", 130);
        refreshCard.Controls.Add(new Label { Text = "刷新间隔", Location = new(20, 47), Size = new(110, 27), ForeColor = Ui.Muted });
        refreshSeconds.Location = new(132, 42); refreshCard.Controls.Add(refreshSeconds);
        refreshCard.Controls.Add(new Label { Text = "秒", Location = new(255, 47), Size = new(40, 27), ForeColor = Ui.Muted });
        refreshCard.Controls.Add(Note("输入秒数或点击上下箭头，修改后自动保存并立即生效。范围 30–3600 秒；60 秒 = 1 分钟。", 20, 88));
        refreshSeconds.BringToFront();

        var updates = Card("GitHub 版本更新", 205);
        checkUpdates.Location = new(20, 42); checkUpdates.Width = 340; checkUpdates.Checked = prefs.CheckUpdates;
        downloadUpdates.Location = new(20, 78); downloadUpdates.Width = 340; downloadUpdates.Checked = prefs.DownloadUpdates; downloadUpdates.Enabled = checkUpdates.Checked;
        var now = new SeaButton("检查更新") { Location = new(20, 118) };
        var folder = new SeaButton("打开更新目录") { Location = new(156, 118) };
        updates.Controls.AddRange([checkUpdates, downloadUpdates, now, folder, Note("仅访问 GitHub 发布信息，不上传设备数据。升级保留本地适配、验证记录和个人设置。", 20, 166)]);
        checkUpdates.CheckedChanged += (_, _) =>
        {
            if (syncing) return;
            prefs.CheckUpdates = downloadUpdates.Enabled = checkUpdates.Checked;
            updatePreferences?.Invoke();
        };
        downloadUpdates.CheckedChanged += (_, _) => { if (!syncing) { prefs.DownloadUpdates = downloadUpdates.Checked; updatePreferences?.Invoke(); } };
        now.Click += (_, _) => checkRelease?.Invoke();
        folder.Click += (_, _) => App.ShowUpdateLocation();

        var picture = Card("自定义桌宠图片", 160);
        imageLabel = Note("内置小鲸鱼", 20, 43); picture.Controls.Add(imageLabel);
        var importImage = new SeaButton("导入图片…") { Location = new(20, 75) };
        var resetImage = new SeaButton("恢复内置角色") { Location = new(156, 75) };
        var sample = new SeaButton("使用随附角色") { Location = new(292, 75) };
        picture.Controls.Add(importImage); picture.Controls.Add(resetImage);
        string samplePath = Path.Combine(AppContext.BaseDirectory, "Examples", "CustomPet", "batterypet-pet.png");
        if (File.Exists(samplePath))
        {
            picture.Controls.Add(sample);
            sample.Click += (_, _) =>
            {
                string path = Path.Combine(AppContext.BaseDirectory, "Examples", "CustomPet", "batterypet-pet.png");
                try
                {
                    prefs.PetImagePath = AssetStore.ImportImage(path); prefs.PetImageName = "BatteryPet 鲸鱼女仆（示例）"; apply(); Sync();
                }
                catch (Exception e) { MessageBox.Show(FindForm(), "示例图片不可用：" + e.Message, "电量桌宠", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
        }
        else sample.Dispose();
        picture.Controls.Add(Note("支持透明 PNG、JPG、GIF 动图、BMP；文件会复制保存，单个不超过 20 MB。", 20, 122));
        importImage.Click += (_, _) => ChooseImage();
        resetImage.Click += (_, _) => { prefs.PetImagePath = ""; prefs.PetImageName = ""; apply(); Sync(); };

        var audio = Card("自定义点击音效", 210);
        sound.Location = new(20, 42); sound.Width = 310; audio.Controls.Add(sound);
        soundLabel = Note("默认轻触音", 20, 82); audio.Controls.Add(soundLabel);
        var importSound = new SeaButton("导入音效…") { Location = new(20, 114) };
        var listen = new SeaButton("试听 / 停止") { Location = new(156, 114) };
        var resetSound = new SeaButton("恢复默认音效") { Location = new(292, 114) };
        audio.Controls.Add(importSound); audio.Controls.Add(listen); audio.Controls.Add(resetSound);
        audio.Controls.Add(Note("支持 WAV / MP3，单个不超过 20 MB；每次最多播放 10 秒。点击才响，拖动不响。", 20, 163));
        importSound.Click += (_, _) => ChooseSound();
        listen.Click += (_, _) =>
        {
            if (previewAudio.IsPlaying) { previewAudio.Stop(); soundLabel.Text = SoundName(); return; }
            string? error = previewAudio.Play(prefs.ClickSoundPath);
            soundLabel.Text = error ?? "正在试听，点击按钮可停止（最多 10 秒）";
        };
        resetSound.Click += (_, _) => { previewAudio.Stop(); prefs.ClickSoundPath = ""; prefs.ClickSoundName = ""; apply(); Sync(); };

        autoStart.CheckedChanged += (_, _) =>
        {
            if (syncing) return;
            setAutoStart?.Invoke(autoStart.Checked); Sync();
        };
        silent.CheckedChanged += (_, _) => { if (!syncing) { prefs.SilentStart = silent.Checked; apply(); } };
        sound.CheckedChanged += (_, _) => { if (!syncing) { prefs.ClickSoundEnabled = sound.Checked; if (!sound.Checked) previewAudio.Stop(); apply(); } };
        refreshSeconds.ValueChanged += (_, _) => { if (!syncing) { prefs.RefreshSeconds = (int)refreshSeconds.Value; applyRefresh(); } };
        SizeChanged += (_, _) => ResizeCards();
        VisibleChanged += (_, _) => { if (!Visible) previewAudio.Stop(); };
        Sync();
    }
    RoundedPanel Card(string title, int height)
    {
        var card = new RoundedPanel { Height = height, Width = 740, Margin = new(0, 0, 0, 12), Padding = new(16) };
        card.Controls.Add(new Label { Text = title, Location = new(20, 15), Size = new(400, 25), Font = Ui.Font(11, FontStyle.Bold), ForeColor = Ui.Ink });
        cards.Add(card); Controls.Add(card); return card;
    }
    static Label Note(string text, int x, int y) => new() { Text = text, Location = new(x, y), AutoSize = false, Size = new(690, 30), Font = Ui.Font(8), ForeColor = Ui.Muted, AutoEllipsis = true };
    void ResizeCards()
    {
        foreach (var card in cards)
        {
            card.Width = Math.Max(400, ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 6);
            // Only stretch explanatory text; stretching the caption covers the numeric editor.
            foreach (var label in card.Controls.OfType<Label>().Where(label => label.AutoEllipsis)) label.Width = Math.Max(100, card.Width - label.Left - (int)(20 * DeviceDpi / 96f));
        }
    }
    string SoundName() => string.IsNullOrEmpty(prefs.ClickSoundPath) ? "默认轻触音" : (File.Exists(prefs.ClickSoundPath) ? "已导入：" + prefs.ClickSoundName : "音效文件不可用，请重新导入");
    public void Sync()
    {
        syncing = true; autoStart.Checked = prefs.AutoStart; silent.Checked = prefs.SilentStart; sound.Checked = prefs.ClickSoundEnabled;
        checkUpdates.Checked = prefs.CheckUpdates; downloadUpdates.Checked = prefs.DownloadUpdates; downloadUpdates.Enabled = prefs.CheckUpdates;
        refreshSeconds.Value = Math.Clamp(prefs.RefreshSeconds, 30, 3600);
        imageLabel.Text = string.IsNullOrEmpty(prefs.PetImagePath) ? "内置小鲸鱼" : File.Exists(prefs.PetImagePath) ? "已导入：" + prefs.PetImageName : "图片文件不可用，桌宠已回退至内置角色";
        soundLabel.Text = SoundName(); syncing = false;
    }
    void ChooseImage()
    {
        using var picker = new OpenFileDialog { Title = "选择自定义桌宠图片", Filter = "桌宠图片|*.png;*.jpg;*.jpeg;*.gif;*.bmp", CheckFileExists = true, Multiselect = false };
        if (picker.ShowDialog(FindForm()) != DialogResult.OK) return;
        try
        {
            string path = AssetStore.ImportImage(picker.FileName);
            prefs.PetImagePath = path; prefs.PetImageName = Path.GetFileName(picker.FileName); apply(); Sync();
        }
        catch (Exception e) { MessageBox.Show(FindForm(), "图片导入失败：" + e.Message, "电量桌宠", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
    void ChooseSound()
    {
        using var picker = new OpenFileDialog { Title = "选择点击音效", Filter = "音频文件|*.wav;*.mp3", CheckFileExists = true, Multiselect = false };
        if (picker.ShowDialog(FindForm()) != DialogResult.OK) return;
        try
        {
            previewAudio.Stop(); string path = AssetStore.ImportSound(picker.FileName);
            string? error = previewAudio.Validate(path); if (error != null) throw new InvalidDataException(error);
            prefs.ClickSoundPath = path; prefs.ClickSoundName = Path.GetFileName(picker.FileName); apply(); Sync();
        }
        catch (Exception e) { MessageBox.Show(FindForm(), "音效导入失败：" + e.Message, "电量桌宠", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
    protected override void Dispose(bool disposing) { if (disposing) previewAudio.Dispose(); base.Dispose(disposing); }
}
