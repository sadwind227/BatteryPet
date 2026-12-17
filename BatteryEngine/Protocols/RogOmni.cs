// SPDX-License-Identifier: MIT
namespace BatteryPet;

static class RogOmni
{
    static byte[] Query(IHidSession port, byte channel, byte family, byte command)
    {
        var request = new byte[64];
        request[0] = channel;
        request[1] = family;
        request[2] = command;
        return port.Request(request, b => b.AsSpan(0, 3).SequenceEqual(request.AsSpan(0, 3)));
    }

    static string? Receiver(string path)
    {
        var parts = path.Split('#');
        if (parts.Length < 3) return null;
        int last = parts[2].LastIndexOf('&');
        return last > 0 ? parts[2][..last].ToUpperInvariant() : null;
    }

    internal static void Collect(List<HidInterface> all, HidInterface hub, DeviceProfile profile,
        Func<HidInterface,IHidSession> open, string? target, ScanResult result, List<string> notes)
    {
        string instance = Receiver(hub.Path) ?? throw new IOException("接收器实例不明确");
        byte[] pairs;
        using (var port = open(hub)) pairs = Query(port, 1, 0xa0, 0);
        if (pairs[3] > 2) throw new IOException("配对数量异常");
        var slots = new Dictionary<byte,string>();
        for (int i = 5; i < 5 + pairs[3] * 4; i += 4)
        {
            byte channel = pairs[i+2];
            if (channel is not (2 or 3) || pairs[i+3] != channel + 2 ||
                !slots.TryAdd(channel, BitConverter.ToUInt16(pairs, i).ToString("X4")))
                throw new IOException("配对通道异常");
        }
        foreach (var (channel, pid) in slots)
        {
            string id = $"{BatteryEngine.Key(hub)}:{channel}:{pid}";
            if (target != null && id != target) continue;
            if (!profile.Children!.TryGetValue(pid, out string? model)) { notes.Add("ROG 未收录子设备 " + pid); continue; }
            bool keyboard = channel == 2;
            try
            {
                var h = all.SingleOrDefault(d => d.Vid == hub.Vid && d.Pid == hub.Pid && d.Error.Length == 0 &&
                    d.InputLength == 64 && d.OutputLength == 64 && d.UsagePage == (keyboard ? 0xff00 : 0xff01) &&
                    d.Path.Contains($"&mi_02&col0{channel}#", StringComparison.OrdinalIgnoreCase) && Receiver(d.Path) == instance);
                if (h == null) throw new IOException("缺少配对接口");
                using var port = open(h);
                var b = Query(port, channel, 0x12, keyboard ? (byte)1 : (byte)7);
                int level = b[keyboard ? 6 : 5], offset = keyboard ? 12 : 8;
                bool charging = keyboard ? b[9] == 1 : b[10] > 0;
                if (level > 100 || (level == 0 && !charging && BitConverter.ToUInt16(b, offset) == 0))
                    throw new IOException("无有效电量，可能休眠或离线");
                result.devices.Add(BatteryEngine.ReadingFor(id, model, profile.Connection, new(level, charging)));
            }
            catch (Exception ex) { result.deviceErrors[id] = ex.Message; notes.Add(model + "：" + ex.Message); }
        }
    }
}
