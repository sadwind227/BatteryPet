// SPDX-License-Identifier: MIT
using System.Security.Cryptography;
using System.Text.Json;

namespace BatteryPet;

static class ReleaseUpdateChecks
{
    sealed class Stub(byte[] bytes) : HttpMessageHandler
    {
        internal int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
        }
    }

    internal static void Run(string folder, Action<bool,string> check)
    {
        var prefs = JsonSerializer.Deserialize<Preferences>("{}")!;
        check(prefs.CheckUpdates && !prefs.DownloadUpdates, "旧设置默认检查更新，自动下载需主动开启");
        string root = Path.Combine(folder, "update-" + Guid.NewGuid().ToString("N"));
        string directory = Path.Combine(root, "BatteryPet-Updates");
        var data = new[] { "settings.json", "adapters/enabled/device.json", "adapters/verification/receipt.json" }
            .Select(name => Path.Combine(root,"BatteryPet",name)).ToArray();
        for (int i = 0; i < data.Length; i++)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(data[i])!);
            File.WriteAllBytes(data[i], [(byte)i, 255]);
        }
        byte[] body = [4,3,2,1];
        string digest = Convert.ToHexString(SHA256.HashData(body));
        var future = new ReleaseInfo("v99.10.0-dev", new Version(99,10,0), digest);
        string Payload(string name, string url) => JsonSerializer.Serialize(new
        {
            tag_name = future.Tag, draft = false, prerelease = false,
            assets = new[] { new { name, browser_download_url = url, digest = "sha256:" + digest } }
        });
        var parsed = ReleaseUpdates.Parse(Payload(future.FileName, future.Url));
        check(parsed == future && parsed.IsNew, "兼容 dev 标签与纯数字版本安装包");
        check(!ReleaseUpdates.Parse(Payload(future.FileName, future.Url).Replace("99.10.0", ReleaseUpdates.Current.ToString())).IsNew,
            "同版本 dev 标签不提示升级");
        check(ReleaseUpdates.Parse(Payload("source.zip", future.Url)).Sha256 == null &&
            ReleaseUpdates.Parse(Payload(future.FileName, "https://example.org/setup.exe")).Sha256 == null,
            "不自动下载源码或跨仓库链接");
        string html = $"<li>sha256:{new string('a',64)}</li><li><a href=\"{new Uri(future.Url).AbsolutePath}\"></a>sha256:{digest}</li>";
        check(ReleaseUpdates.ParseAssets(future with { Sha256 = null }, html) == future, "限流回退只使用对应附件的摘要");

        var stub = new Stub(body);
        using var client = new HttpClient(stub);
        string Fetch(ReleaseInfo info, CancellationToken token = default) =>
            Task.Run(() => ReleaseUpdates.Download(client,info,directory,token)).GetAwaiter().GetResult();
        var path = Fetch(parsed);
        check(File.ReadAllBytes(path).SequenceEqual(body) && Fetch(parsed) == path && stub.Calls == 1,
            "校验成功后保存，重复检查复用已验证文件");
        var verified = ReleaseUpdates.SnapshotVerified(parsed, path);
        check(ReleaseUpdates.MatchesVerified(verified, parsed, directory) &&
            !ReleaseUpdates.MatchesVerified(verified, parsed with { Tag = "v99.10.1" }, directory) &&
            !ReleaseUpdates.MatchesVerified(verified, parsed with { Sha256 = new string('0', 64) }, directory),
            "已验证安装包快照匹配版本与摘要，变更后失效");
        File.WriteAllBytes(path, [1, 2, 3]);
        check(!ReleaseUpdates.MatchesVerified(verified, parsed, directory), "磁盘安装包大小变化后重新校验");
        File.WriteAllBytes(path, body);
        path = Fetch(parsed);
        bool failed = false;
        try { Fetch(parsed with { Sha256 = new string('0',64) }); }
        catch (InvalidDataException) { failed = true; }
        check(failed && File.ReadAllBytes(path).SequenceEqual(body) && !Directory.EnumerateFiles(directory,"*.part").Any(),
            "错误摘要不替换原包，清除临时文件");
        bool cancelled = false;
        try { Fetch(parsed, new CancellationToken(true)); }
        catch (OperationCanceledException) { cancelled = true; }
        check(cancelled, "取消下载不触发安装");
        check(data.Select((p,i) => File.ReadAllBytes(p).SequenceEqual(new byte[]{(byte)i,255})).All(v => v)
            && !ReleaseUpdates.Folder.StartsWith(NativeAdapters.Storage, StringComparison.OrdinalIgnoreCase),
            "更新缓存独立，设置、启用适配与验证记录字节不变");
        File.Delete(path);
    }
}
