using System.Runtime.InteropServices;

namespace Pcio.Lighting.Enttec;

public sealed class FtdiConnection : IFtdiConnection
{
    private IntPtr _handle;
    private bool _disposed;

    public void Open(string serialNumber)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(serialNumber);
        if (_handle != IntPtr.Zero) throw new InvalidOperationException("The FTDI connection is already open.");
        var matches = FtdiDeviceDiscovery.GetDevices().Where(device => device.SerialNumber == serialNumber).ToArray();
        if (matches.Length != 1 || matches[0].DeviceId != 0x04036001 || matches[0].IsOpen)
        {
            throw new InvalidOperationException("The selected adapter is missing, ambiguous, unsupported, or already in use. Refresh devices and verify its identity.");
        }
        Check(FT_OpenEx(serialNumber, 1, out _handle), "open selected adapter by serial number");
        Check(FT_ResetDevice(_handle), "reset adapter");
        Check(FT_SetBitMode(_handle, 0, 0), "select UART mode");
        Check(FT_SetBaudRate(_handle, 250000), "set 250000 baud");
        Check(FT_SetDataCharacteristics(_handle, 8, 2, 0), "set 8 data bits, 2 stop bits, no parity");
        Check(FT_SetFlowControl(_handle, 0, 0, 0), "disable flow control");
        Check(FT_SetTimeouts(_handle, 500, 500), "set I/O timeouts");
        Check(FT_SetLatencyTimer(_handle, 1), "set latency timer");
        Check(FT_Purge(_handle, 3), "purge buffers");
        Check(FT_ClrRts(_handle), "clear RTS");
        SetBreak(false);
    }

    public void SetBreak(bool enabled) => Check(enabled ? FT_SetBreakOn(Handle) : FT_SetBreakOff(Handle), enabled ? "assert break" : "release break");

    public int Write(byte[] frame)
    {
        Check(FT_Write(Handle, frame, (uint)frame.Length, out var written), "write DMX frame");
        return checked((int)written);
    }

    public uint GetPendingTransmitBytes()
    {
        Check(FT_GetStatus(Handle, out _, out var transmitBytes, out _), "read transmit queue");
        return transmitBytes;
    }

    private IntPtr Handle => _handle != IntPtr.Zero && !_disposed ? _handle : throw new InvalidOperationException("The FTDI adapter is not open.");

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_handle == IntPtr.Zero) return;
        var handle = _handle;
        _handle = IntPtr.Zero;
        Check(FT_Close(handle), "close adapter");
    }

    private static void Check(uint status, string operation)
    {
        if (status != 0) throw new InvalidOperationException($"Could not {operation}: FTDI status {status}.");
    }

    [DllImport("ftd2xx.dll", ExactSpelling = true, CharSet = CharSet.Ansi)]
    private static extern uint FT_OpenEx(string serialNumber, uint flags, out IntPtr handle);
    [DllImport("ftd2xx.dll", ExactSpelling = true)]
    private static extern uint FT_ResetDevice(IntPtr handle);
    [DllImport("ftd2xx.dll", ExactSpelling = true)]
    private static extern uint FT_SetBitMode(IntPtr handle, byte mask, byte mode);
    [DllImport("ftd2xx.dll", ExactSpelling = true)]
    private static extern uint FT_SetBaudRate(IntPtr handle, uint baudRate);
    [DllImport("ftd2xx.dll", ExactSpelling = true)]
    private static extern uint FT_SetDataCharacteristics(IntPtr handle, byte wordLength, byte stopBits, byte parity);
    [DllImport("ftd2xx.dll", ExactSpelling = true)]
    private static extern uint FT_SetFlowControl(IntPtr handle, ushort flowControl, byte xon, byte xoff);
    [DllImport("ftd2xx.dll", ExactSpelling = true)]
    private static extern uint FT_SetTimeouts(IntPtr handle, uint readTimeout, uint writeTimeout);
    [DllImport("ftd2xx.dll", ExactSpelling = true)]
    private static extern uint FT_SetLatencyTimer(IntPtr handle, byte latency);
    [DllImport("ftd2xx.dll", ExactSpelling = true)]
    private static extern uint FT_Purge(IntPtr handle, uint mask);
    [DllImport("ftd2xx.dll", ExactSpelling = true)]
    private static extern uint FT_ClrRts(IntPtr handle);
    [DllImport("ftd2xx.dll", ExactSpelling = true)]
    private static extern uint FT_SetBreakOn(IntPtr handle);
    [DllImport("ftd2xx.dll", ExactSpelling = true)]
    private static extern uint FT_SetBreakOff(IntPtr handle);
    [DllImport("ftd2xx.dll", ExactSpelling = true)]
    private static extern uint FT_Write(IntPtr handle, byte[] buffer, uint count, out uint written);
    [DllImport("ftd2xx.dll", ExactSpelling = true)]
    private static extern uint FT_GetStatus(IntPtr handle, out uint receiveBytes, out uint transmitBytes, out uint events);
    [DllImport("ftd2xx.dll", ExactSpelling = true)]
    private static extern uint FT_Close(IntPtr handle);
}
