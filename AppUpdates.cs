// SPDX-License-Identifier: MIT
using System.Diagnostics;

namespace BatteryPet;

sealed partial class App
{
    readonly System.Windows.Forms.Timer updateTimer = new() { Interval = 6 * 60 * 60 * 1000 };
    bool checkingUpdate;
    bool lastCheckUpdates, lastDownloadUpdates;
    string? notifiedTag;
    CancellationTokenSource? backgroundUpdate;
    VerifiedDownload? verifiedDownload;

    void UpdatePreferences()
    {
        Save();
        bool enableTriggered = prefs.CheckUpdates && (!lastCheckUpdates || (prefs.DownloadUpdates && !lastDownloadUpdates));
        lastCheckUpdates = prefs.CheckUpdates;
        lastDownloadUpdates = prefs.DownloadUpdates;
        if (!prefs.CheckUpdates || !prefs.DownloadUpdates) backgroundUpdate?.Cancel();
        if (enableTriggered && !checkingUpdate) CheckRelease(false);
    }

    internal static void ShowUpdateLocation(string? page = null)
    {
        try
        {
            if (page == null) Directory.CreateDirectory(ReleaseUpdates.Folder);
            Process.Start(new ProcessStartInfo(page ?? ReleaseUpdates.Folder) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "无法打开更新位置"); }
    }

    async void CheckRelease(bool manual)
    {
        if (closing || (!manual && (demo || !prefs.CheckUpdates))) return;
        if (checkingUpdate)
        {
            if (manual) MessageBox.Show("正在检查或下载更新，请稍后再试。", "电量桌宠");
            return;
        }
        checkingUpdate = true;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(shutdown.Token);
        if (!manual) backgroundUpdate = operation;
        var token = operation.Token;
        try
        {
            var release = await ReleaseUpdates.Latest(token);
            token.ThrowIfCancellationRequested();
            if (!release.IsNew)
            {
                if (manual) MessageBox.Show($"当前版本 v{ReleaseUpdates.Current} 已是最新版本。", "检查更新");
                return;
            }
            string title = "电量桌宠发现新版本 " + release.Tag;
            if (!manual && notifiedTag != release.Tag)
            {
                manager.ShowBalloonTip(8000, title, "可从托盘菜单「检查更新」查看或下载。", ToolTipIcon.Info);
                notifiedTag = release.Tag;
            }
            if (release.Sha256 == null)
            {
                if (manual && MessageBox.Show("该版本没有可校验的标准安装包。打开 GitHub 发布页？", title,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) ShowUpdateLocation(release.Page);
                return;
            }
            if (!manual && !prefs.DownloadUpdates) return;
            if (!manual && ReleaseUpdates.MatchesVerified(verifiedDownload, release, ReleaseUpdates.Folder)) return;
            if (manual)
            {
                var choice = MessageBox.Show($"当前 v{ReleaseUpdates.Current}，最新 {release.Tag}。\n\n是否下载安装包？下载后由你手动安装，保留本地适配与验证记录。\n选择“否”可查看发布说明。",
                title, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (choice == DialogResult.No) ShowUpdateLocation(release.Page);
                if (choice != DialogResult.Yes) return;
                manager.ShowBalloonTip(4000, title, "正在下载并校验安装包…", ToolTipIcon.Info);
            }
            string path = await Task.Run(() => ReleaseUpdates.Download(ReleaseUpdates.Client, release, ReleaseUpdates.Folder, token), token);
            token.ThrowIfCancellationRequested();
            bool alreadyNotified = verifiedDownload?.Tag == release.Tag;
            verifiedDownload = ReleaseUpdates.SnapshotVerified(release, path);
            const string instructions = "安装包已通过 SHA-256 校验。请先从托盘退出旧版，再运行安装包。";
            if (manual)
            {
                if (MessageBox.Show(instructions + "\n\n打开下载目录？", title, MessageBoxButtons.YesNo) == DialogResult.Yes)
                    ShowUpdateLocation();
            }
            else if (!alreadyNotified)
            {
                manager.ShowBalloonTip(8000, title, instructions + "托盘菜单可打开更新目录。", ToolTipIcon.Info);
            }
        }
        catch (Exception ex) when (!closing && !token.IsCancellationRequested)
        {
            string reason = ex is OperationCanceledException ? "网络请求超时" : ex.Message;
            if (manual) MessageBox.Show(reason, "检查或下载更新失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else if (prefs.DownloadUpdates && notifiedTag != null)
                manager.ShowBalloonTip(6000, "更新未完成", "请稍后从托盘菜单手动检查更新。", ToolTipIcon.Warning);
        }
        catch (Exception) when (closing || token.IsCancellationRequested) { }
        finally { backgroundUpdate = null; checkingUpdate = false; }
    }
}
