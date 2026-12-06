using System.Runtime.InteropServices;
using System.Text;

namespace Pcio.Lighting.Enttec;

public sealed record FtdiDeviceInfo(string Description, string SerialNumber, uint DeviceId, bool IsOpen)
{
    public string DisplayName => $"{Description} | serial: {(string.IsNullOrWhiteSpace(SerialNumber) ? "unavailable" : SerialNumber)} | VID:PID {DeviceId >> 16:X4}:{DeviceId & 0xFFFF:X4} | {(IsOpen ? "in use" : "available")}";
}

public static class FtdiDeviceDiscovery
{
    public static IReadOnlyList<FtdiDeviceInfo> GetDevices()
    {
        CheckStatus(FT_CreateDeviceInfoList(out var count), "enumerate FTDI devices");
        var devices = new List<FtdiDeviceInfo>();
        for (uint index = 0; index < count; index++)
        {
            var serial = new StringBuilder(16);
            var description = new StringBuilder(64);
            CheckStatus(FT_GetDeviceInfoDetail(index, out var flags, out _, out var id, out _, serial, description, out _),
                $"read FTDI device {index} details");
            devices.Add(new FtdiDeviceInfo(description.ToString(), serial.ToString(), id, (flags & 1) != 0));
        }

        return devices;
    }

    private static void CheckStatus(uint status, string operation)
    {
        if (status != 0)
        {
            throw new InvalidOperationException($"Could not {operation}: FTDI status {status}.");
        }
    }

    [DllImport("ftd2xx.dll", CallingConvention = CallingConvention.Winapi)]
    private static extern uint FT_CreateDeviceInfoList(out uint deviceCount);

    [DllImport("ftd2xx.dll", CallingConvention = CallingConvention.Winapi, CharSet = CharSet.Ansi, ExactSpelling = true)]
    private static extern uint FT_GetDeviceInfoDetail(uint index, out uint flags, out uint type, out uint id,
        out uint locationId, StringBuilder serialNumber, StringBuilder description, out IntPtr handle);
}
