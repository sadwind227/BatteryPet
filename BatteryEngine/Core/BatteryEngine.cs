// SPDX-License-Identifier: MIT
using System.Text.Json;

namespace BatteryPet;

sealed record DeviceProfile(string Protocol, string Vid, string[] Pids, string Model,
    string? Page = null, int Usage = 0, int Input = 0, int Output = 0, int Feature = 0,
    string PathPart = "", string Connection = "2.4G", string? Child = null,
    Dictionary<string,string>? Children = null)
{
    internal int Vendor => Convert.ToUInt16(Vid, 16);
    internal bool Matches(HidInterface h) => h.Error.Length == 0 &&
        (Page == null || h.UsagePage == Convert.ToUInt16(Page, 16)) &&
        (Usage == 0 || Usage == h.Usage) && (Input == 0 || Input == h.InputLength) &&
        (Output == 0 || Output == h.OutputLength) && (Feature == 0 || Feature == h.FeatureLength) &&
        h.Path.Contains(PathPart, StringComparison.OrdinalIgnoreCase);
}

static class BatteryEngine
{
    static readonly Dictionary<string, Func<IHidSession,DeviceProfile,Sample>> Readers = new()
    {
        ["razer255"] = MouseProtocols.Razer,
        ["mchose4d"] = MouseProtocols.Mchose,
        ["compx"] = MouseProtocols.Compx
    };
    internal static readonly Dictionary<(int,int),DeviceProfile> Catalog = Load();

    static Dictionary<(int,int),DeviceProfile> Load()
    {
        using var data = typeof(BatteryEngine).Assembly.GetManifestResourceStream("BatteryPet.HidCatalog")!;
        var profiles = JsonSerializer.Deserialize<DeviceProfile[]>(data, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var result = new Dictionary<(int,int),DeviceProfile>();
        foreach (var p in profiles)
        {
            if (p.Protocol is not ("hidpp" or "omni") && !Readers.ContainsKey(p.Protocol))
                throw new InvalidDataException(p.Protocol);
            foreach (string pid in p.Pids) result.Add((p.Vendor, Convert.ToUInt16(pid, 16)), p);
        }
        return result;
    }

    internal static bool IsLogitech(HidInterface h) => Catalog.GetValueOrDefault((h.Vid,h.Pid))?.Protocol == "hidpp";
    internal static string Key(HidInterface h) => "hid:" + NativeLogitech.Hash(h.Path.ToUpperInvariant())[..24];
    internal static Reading ReadingFor(string id, string name, string connection, Sample sample) => new()
    {
        id = id, name = name, connection = connection, source = "hid", percent = sample.Level,
        charging = sample.Charging == true, charge_known = sample.Charging.HasValue,
        queriedAt = DateTimeOffset.UtcNow, status = sample.Charging.HasValue ? "已连接" : "已连接 · 充电状态未知"
    };

    public static ScanResult Scan(string? target) =>
        Scan(NativeHid.Enumerate(), target, h => new NativeHid(h.Path, true));

    internal static ScanResult Scan(List<HidInterface> all, string? target, Func<HidInterface,IHidSession> open)
    {
        var result = new ScanResult();
        var notes = new List<string>();
        if (all.Any(IsLogitech) && target?.StartsWith("hid:", StringComparison.Ordinal) != true)
        {
            result = NativeLogitech.Scan(all, target, open);
            notes.Add(result.message);
        }
        var unique = all.DistinctBy(h => h.Path, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var h in unique)
        {
            if (!Catalog.TryGetValue((h.Vid,h.Pid), out var p) || p.Protocol == "hidpp" || !p.Matches(h)) continue;
            var key = Key(h);
            if (target != null && !(p.Protocol == "omni" ? target.StartsWith(key + ":", StringComparison.Ordinal) : key == target)) continue;
            try
            {
                if (p.Protocol == "omni")
                    RogOmni.Collect(unique, h, p, open, target, result, notes);
                else
                {
                    using var session = open(h);
                    result.devices.Add(ReadingFor(key, p.Model, p.Connection, Readers[p.Protocol](session, p)));
                }
            }
            catch (Exception ex)
            {
                if (p.Protocol != "omni") result.deviceErrors[key] = ex.Message;
                notes.Add(p.Model + "：" + ex.Message);
            }
        }
        result.message = notes.Count > 0 ? string.Join("；", notes.Distinct()) :
            result.devices.Count > 0 ? "电量已更新" : "未发现匹配的 HID 设备或设备已离线";
        return result;
    }
}
