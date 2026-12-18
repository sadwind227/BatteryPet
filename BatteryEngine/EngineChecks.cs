// SPDX-License-Identifier: MIT
namespace BatteryPet;

static class EngineChecks
{
    sealed class Fake(Func<byte[],byte[]?> answer) : IHidSession
    {
        byte[]? pending;
        public void Write(byte[] data) => pending = answer(data);
        public void Output(byte[] data) => Write(data);
        public void QueryFeature(byte[] data) => Write(data);
        public byte[]? Read(int timeout) => Interlocked.Exchange(ref pending, null);
        public byte[] Feature(int id, int length) => pending ?? [];
        public void Dispose() { }
    }

    internal static void Run(Action<bool,string> check)
    {
        var atk = new HidInterface("a",0x373b,0x1278,0,0xff02,1,17,17,0,"","","","");
        var second = atk with { Path = "b" };
        byte[] frame = Convert.FromHexString("080400000002640010DD000000000000F6");
        var result = BatteryEngine.Scan([atk,second,atk], null, h => new Fake(q =>
            q.Length == 17 && q[0] == 8 && q[1] == 4 && q[16] == 0x49 ? frame : null));
        check(result.devices.Count == 2 && result.devices.All(r => r.percent == 100 && !r.charging) &&
            result.devices[0].id != result.devices[1].id, "ATK 抓包校验、重复路径去重和相同 PID 双接收器");
        int opened = 0;
        frame[6]--;
        result = BatteryEngine.Scan([atk,second],BatteryEngine.Key(second),h => { opened++; return new Fake(_ => frame); });
        check(opened == 1 && result.devices.Count == 0, "单查隔离且校验和错误不生成电量");
        BatteryEngine.Scan([atk with { Pid = 0x1262 }, atk with { UsagePage = 1 }, atk with { InputLength = 16 }],
            null,h => { opened++; return new Fake(_ => null); });
        check(opened == 1, "耳机、非厂商接口和长度错误不发查询");
        var razer = atk with { Vid = 0x1532, Pid = 0x007b, FeatureLength = 91 };
        byte[] Razer(byte[] q)
        {
            if (q[2] != 255 || q[7] != 7 || q[89] != (5 ^ q[8])) return [];
            q[1] = 2;
            q[10] = q[8] == 0x80 ? (byte)51 : (byte)1;
            q[89] ^= q[10];
            return q;
        }
        result = BatteryEngine.Scan([razer],null,_ => new Fake(Razer));
        check(result.devices.Single() is { percent:20, charging:true }, "雷蛇低原始值按 255 缩放并独立查询充电");
        result = BatteryEngine.Scan([razer],null,_ => new Fake(q => q[8] == 0x84 ? null : Razer(q)));
        check(!result.devices.Single().charge_known, "雷蛇充电未应答保持未知");
        var k7 = atk with { Path="k&mi_02#", Vid=0x3837, Pid=0x1014, UsagePage=0xff01, InputLength=64, OutputLength=64 };
        byte[] K7(byte linked)
        {
            byte[] b = new byte[64];
            Convert.FromHexString("4D0101100009000037382640").CopyTo(b,0);
            b[18]=linked; b[19]=1; b[20]=72;
            for (int i=2; i<24; i++) b[24] ^= b[i];
            return b;
        }
        check(BatteryEngine.Scan([k7],null,_ => new Fake(q => q[8]==8 ? K7(2) : null)).devices.Single()
            is { percent:72, charging:true }, "迈从子设备标识、XOR 和充电");
        check(BatteryEngine.Scan([k7],null,_ => new Fake(q => K7(0))).devices.Count == 0,"迈从离线拒绝残留值");
        var merged = ProviderRunner.Merge([BatteryEngine.Scan([k7], null, _ => new Fake(q => K7(0))), new ScanResult()]);
        check(merged.deviceErrors.GetValueOrDefault(BatteryEngine.Key(k7)) == "鼠标离线" &&
            !merged.deviceErrors.ContainsKey(BatteryEngine.Key(atk)), "合并保留目标离线原因，不污染其他设备");
        HidInterface Omni(int col,string instance) => k7 with { Vid=0x0b05, Pid=0x1ace,
            Path=$"hid#v&mi_02&col0{col}#{instance}&000{col}#guid", UsagePage=col==1 ? 0xff02 : 0xfefe+col };
        var hub = Omni(1,"A");
        byte[] Reply(byte[] q)
        {
            if (q[0]==1) Convert.FromHexString("01A0000200421B0204941A0305").CopyTo(q,0);
            if (q[0]==2) q[6]=87;
            if (q[0]==3) q[5]=32;
            return q;
        }
        result = BatteryEngine.Scan([hub,Omni(2,"A"),Omni(3,"A"),Omni(3,"B")],null,_=>new Fake(Reply));
        check(result.devices.Select(r=>r.percent).SequenceEqual(new int?[]{87,32}),"Omni 同接收器双通道与异接收器隔离");
        result = BatteryEngine.Scan([hub,Omni(2,"A"),Omni(2,"A"),Omni(3,"A")],null,_=>new Fake(Reply));
        check(result.devices.Select(r=>r.percent).SequenceEqual(new int?[]{87,32}),"Omni 存在重复路径时不抛异常");
        check(BatteryEngine.Scan([hub,Omni(3,"A")],null,_=>new Fake(q=>q[0]==1 ? Reply(q) : q)).devices.Count==0,
            "Omni 无电压全零帧不报低电");
        check(NativeLogitech.ParseBattery([0,4,0])==null && NativeLogitech.ParseBattery([20,0,6])==null,
            "HID++ 粗略等级和温度错误不生成百分比");
    }
}
