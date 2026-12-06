using System.Diagnostics;
using Pcio.Lighting.Core.Abstractions;

namespace Pcio.Lighting.Enttec;

public sealed class EnttecOpenDmx : IDmxOutput, IDisposable
{
    private readonly string _serialNumber;
    private readonly IFtdiConnection _connection;
    private bool _opened;
    private bool _disposed;

    public EnttecOpenDmx(string serialNumber, IFtdiConnection? connection = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serialNumber);
        _serialNumber = serialNumber;
        _connection = connection ?? new FtdiConnection();
    }

    public void SendFrame(ReadOnlyMemory<byte> channelValues)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (channelValues.Length != 512) throw new ArgumentException("A DMX frame must contain 512 channel values.", nameof(channelValues));
        if (!_opened)
        {
            _connection.Open(_serialNumber);
            _opened = true;
        }

        var frame = new byte[513];
        channelValues.Span.CopyTo(frame.AsSpan(1));
        _connection.SetBreak(true);
        Thread.Sleep(1);
        _connection.SetBreak(false);
        Thread.Sleep(1);
        if (_connection.Write(frame) != frame.Length)
        {
            throw new InvalidOperationException("FTDI accepted an incomplete DMX frame. Output has been stopped.");
        }

        var started = Stopwatch.GetTimestamp();
        while (_connection.GetPendingTransmitBytes() != 0)
        {
            if (Stopwatch.GetElapsedTime(started) >= TimeSpan.FromMilliseconds(500))
            {
                throw new TimeoutException("FTDI transmit queue did not drain within 500 ms.");
            }
            Thread.Sleep(1);
        }

        // Host queue completion is not UART completion: allow a full 513-byte 8N2 frame to leave the chip before the next break.
        Thread.Sleep(23);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _connection.Dispose();
    }
}
