// SPDX-License-Identifier: MIT
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BatteryPet;

sealed record VerifiedDownload(string Tag, string Path, string Sha256, long Length, long LastWriteUtcTicks);

sealed record ReleaseInfo(string Tag, Version Version, string? Sha256)
{
    internal string FileName => $"BatteryPet-v{Version}-Setup.exe";
    internal string Page => $"{ReleaseUpdates.Repository}/releases/tag/{Tag}";
    internal string Url => $"{ReleaseUpdates.Repository}/releases/download/{Tag}/{FileName}";
    internal bool IsNew => Version > ReleaseUpdates.Current;
}

static class ReleaseUpdates
{
    internal const string Repository = "https://github.com/sadwind227/BatteryPet";
    const string Api = "https://api.github.com/repos/sadwind227/BatteryPet/releases/latest";
    internal static readonly string Folder = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "BatteryPet-Updates");
    internal static readonly Version Current = new(typeof(ReleaseUpdates).Assembly.GetName().Version!.ToString(3));
    internal static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(10), MaxResponseContentBufferSize = 4_000_000 };
    const int MaxBytes = 512 * 1024 * 1024;

    static ReleaseUpdates()
    {
        Client.DefaultRequestHeaders.UserAgent.ParseAdd($"BatteryPet/{Current}");
    }

    static ReleaseInfo FromTag(string tag)
    {
        var match = Regex.Match(tag, @"\Av?([0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6})(?:-[a-zA-Z0-9.-]{1,40})?\z");
        if (!match.Success) throw new InvalidDataException("无法识别 GitHub 发布版本");
        return new(tag, Version.Parse(match.Groups[1].Value), null);
    }

    internal static ReleaseInfo Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean())
            throw new InvalidDataException("该版本未标记为正式发布");
        var release = FromTag(root.GetProperty("tag_name").GetString() ?? "");
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != release.FileName ||
                asset.GetProperty("browser_download_url").GetString() != release.Url ||
                !asset.TryGetProperty("digest", out var digest)) continue;
            var hash = digest.GetString() ?? "";
            if (Regex.IsMatch(hash, @"\Asha256:[0-9a-fA-F]{64}\z"))
                return release with { Sha256 = hash[7..] };
        }
        return release;
    }

    internal static ReleaseInfo ParseAssets(ReleaseInfo release, string html)
    {
        // A digest must belong to the same list item as the exact installer link.
        foreach (var item in html.Split("</li>", StringSplitOptions.None))
        {
            if (!item.Contains("href=\"" + new Uri(release.Url).AbsolutePath + "\"", StringComparison.Ordinal)) continue;
            var matches = Regex.Matches(item, @"sha256:([a-fA-F0-9]{64})\b").Select(m => m.Groups[1].Value).Distinct().ToArray();
            if (matches.Length == 1) return release with { Sha256 = matches[0] };
        }
        return release;
    }

    internal static async Task<ReleaseInfo> Latest(CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var ct = deadline.Token;
        try { return Parse(await Client.GetStringAsync(Api, ct).ConfigureAwait(false)); }
        catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests or null)
        {
            using var response = await Client.GetAsync(Repository + "/releases/latest", HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            string url = response.RequestMessage?.RequestUri?.AbsoluteUri ?? "";
            const string prefix = Repository + "/releases/tag/";
            if (!url.StartsWith(prefix, StringComparison.Ordinal)) throw new InvalidDataException("未找到 GitHub 最新发布");
            var release = FromTag(url[prefix.Length..]);
            if (!release.IsNew) return release;
            var html = await Client.GetStringAsync(Repository + "/releases/expanded_assets/" + release.Tag, ct).ConfigureAwait(false);
            return ParseAssets(release, html);
        }
    }

    internal static async Task<string> Download(HttpClient client, ReleaseInfo release, string folder, CancellationToken token)
    {
        if (!release.IsNew || release.Sha256 == null || FromTag(release.Tag).Version != release.Version)
            throw new InvalidDataException("缺少可验证的新版本安装包");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, release.FileName);
        if (File.Exists(path))
        {
            await using var existing = File.OpenRead(path);
            if (Convert.ToHexString(await SHA256.HashDataAsync(existing, token)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
                return path;
        }
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        var ct = deadline.Token;
        try
        {
            using var response = await client.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaxBytes) throw new InvalidDataException("安装包超过 512 MB");
            await using (var input = await response.Content.ReadAsStreamAsync(ct))
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, ct)) > 0)
                {
                    total += read;
                    if (total > MaxBytes) throw new InvalidDataException("安装包超过 512 MB");
                    hash.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), ct);
                }
                if (total == 0 || !Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("安装包 SHA-256 校验失败，已取消保存");
            }
            ct.ThrowIfCancellationRequested();
            File.Move(temp, path, true);
            return path;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static VerifiedDownload SnapshotVerified(ReleaseInfo release, string path)
    {
        var info = new FileInfo(path);
        return new(release.Tag, path, release.Sha256!, info.Length, info.LastWriteTimeUtc.Ticks);
    }

    internal static bool MatchesVerified(VerifiedDownload? cached, ReleaseInfo release, string folder)
    {
        if (cached == null || cached.Tag != release.Tag || release.Sha256 == null) return false;
        if (!cached.Sha256.Equals(release.Sha256, StringComparison.OrdinalIgnoreCase)) return false;
        string expectedPath = Path.Combine(folder, release.FileName);
        if (!cached.Path.Equals(expectedPath, StringComparison.OrdinalIgnoreCase) || !File.Exists(cached.Path)) return false;
        var info = new FileInfo(cached.Path);
        return info.Length == cached.Length && info.LastWriteTimeUtc.Ticks == cached.LastWriteUtcTicks;
    }
}
