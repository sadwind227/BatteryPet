// SPDX-License-Identifier: MIT
using System.ComponentModel;

namespace BatteryPet;

readonly record struct Sample(int Level, bool? Charging);

static class MouseProtocols
{
    static byte Xor(byte[] data, int start, int end)
    {
        byte value = 0;
        for (int i = start; i < end; i++) value ^= data[i];
        return value;
    }

    static byte RazerValue(IHidSession port, byte command)
    {
        var query = new byte[91];
        query[2] = 0xff;
        query[6] = 2;
        query[7] = 7;
        query[8] = command;
        query[89] = Xor(query, 3, 89);
        port.QueryFeature(query);
        for (int i = 0; i < 5; i++)
        {
            Thread.Sleep(15);
            var b = port.Feature(0, 91);
            if (b.Length != 91 || b[0] != 0 || b[2] != query[2] || b[7] != 7 ||
                b[8] != command || b[89] != Xor(b, 3, 89)) continue;
            if (b[1] == 2 && b[6] == 2) return b[10];
            if (b[1] is 3 or 4 or 5) break;
        }
        throw new IOException("雷蛇查询未成功，可能休眠或离线");
    }

    internal static Sample Razer(IHidSession port, DeviceProfile profile)
    {
        int level = (RazerValue(port, 0x80) * 100 + 127) / 255;
        bool? charging = null;
        try { charging = RazerValue(port, 0x84) switch { 0 => false, 1 => true, _ => null }; }
        catch (Exception ex) when (ex is IOException or Win32Exception) { /* independent optional query */ }
        return new(level, charging);
    }

    internal static Sample Compx(IHidSession port, DeviceProfile profile)
    {
        var query = new byte[17];
        query[0] = 8;
        query[1] = 4;
        query[16] = 0x49;
        var b = port.Request(query, frame => frame[0] == 8 && frame[1] == 4 &&
            (frame.Skip(1).Sum(v => (int)v) & 255) == 0x4d &&
            frame[6] <= 100 && frame[7] <= 1 && (frame[8] | frame[9]) != 0, control: true);
        return new(b[6], b[7] == 1);
    }

    internal static Sample Mchose(IHidSession port, DeviceProfile profile)
    {
        var query = new byte[64];
        query[0] = 0x4d;
        query[1] = query[2] = 1;
        query[5] = 9;
        query[8] = Xor(query, 2, 8);
        var b = port.Request(query, f => f[0] == 0x4d && f[1] == 1 && f[2] == 1 &&
            f[3] == 16 && f[4] == 0 && f[5] == 9 && f[6] == 0 && f[24] == Xor(f, 2, 24) &&
            f.AsSpan(25).IndexOfAnyExcept((byte)0) < 0 && BitConverter.ToUInt16(f, 8) == profile.Vendor &&
            BitConverter.ToUInt16(f, 10) == Convert.ToUInt16(profile.Child, 16));
        if (b[18] == 0) throw new IOException("鼠标离线");
        if (b[18] != 2 || b[19] > 1 || b[20] > 100) throw new IOException("设备状态无效");
        return new(b[20], b[19] == 1);
    }
}
