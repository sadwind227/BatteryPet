// SPDX-License-Identifier: MIT
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace BatteryPet;

interface IHidSession : ILogitechTransport
{
    byte[] Feature(int id, int length);
    void QueryFeature(byte[] report);
    void Output(byte[] report);
}

sealed partial class NativeHid
{
    [DllImport("hid.dll", SetLastError = true)]
    static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] data, int length);
    [DllImport("hid.dll", SetLastError = true)]
    static extern bool HidD_SetOutputReport(SafeFileHandle handle, byte[] data, int length);

    public void QueryFeature(byte[] report)
    {
        if (report.Length != Capabilities.FeatureLength) throw new InvalidDataException("Feature 长度不符");
        if (!HidD_SetFeature(handle, report, report.Length)) throw Error("Feature 查询失败");
    }

    public void Output(byte[] report)
    {
        if (report.Length != Capabilities.OutputLength) throw new InvalidDataException("Output 长度不符");
        if (!HidD_SetOutputReport(handle, report, report.Length)) throw Error("Output 查询失败");
    }
}

static class HidExchange
{
    internal static byte[] Request(this IHidSession session, byte[] request, Func<byte[], bool> matches, bool control = false)
    {
        // Only consume reports queued on this newly opened handle.
        for (int i = 0; i < 8 && session.Read(2) != null; i++) { }
        if (control) session.Output(request); else session.Write(request);
        var timer = Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < 750)
        {
            var reply = session.Read(Math.Max(1, 750 - (int)timer.ElapsedMilliseconds));
            if (reply == null) break;
            if (reply.Length == request.Length && matches(reply)) return reply;
        }
        throw new IOException("未收到有效应答，可能休眠或离线");
    }
}
