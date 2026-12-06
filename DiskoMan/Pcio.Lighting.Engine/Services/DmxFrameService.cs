using System.Diagnostics;
using Pcio.Lighting.Core.Abstractions;

namespace Pcio.Lighting.Engine.Services;

public sealed class DmxFrameService : IDisposable
{
    private readonly IDmxOutput _output;
    private readonly CancellationTokenSource _stop = new();
    private readonly Thread _thread;
    private byte[] _frame;
    private long _frames;
    private Exception? _error;
    private bool _disposed;
    private byte[]? _shutdownFrame;

    public DmxFrameService(IDmxOutput output, ReadOnlySpan<byte> initialFrame)
    {
        ArgumentNullException.ThrowIfNull(output);
        _output = output;
        _frame = CopyFrame(initialFrame);
        _thread = new Thread(Run) { IsBackground = true, Name = "DMX output" };
        _thread.Start();
    }

    public void PublishFrame(ReadOnlySpan<byte> frame)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Volatile.Write(ref _frame, CopyFrame(frame));
    }

    public void StopWithFrame(ReadOnlySpan<byte> frame)
    {
        if (_disposed) return;
        _shutdownFrame = CopyFrame(frame);
        Dispose();
    }

    private static byte[] CopyFrame(ReadOnlySpan<byte> frame)
    {
        if (frame.Length != 512)
        {
            throw new ArgumentException("A DMX universe frame must contain exactly 512 channel values.", nameof(frame));
        }

        return frame.ToArray();
    }

    public long FrameCount => Interlocked.Read(ref _frames);
    public Exception? Error => Volatile.Read(ref _error);
    public bool IsRunning => _thread.IsAlive && Error is null;

    private void Run()
    {
        var interval = TimeSpan.FromMilliseconds(33);
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var started = Stopwatch.GetTimestamp();
                _output.SendFrame(Volatile.Read(ref _frame));
                Interlocked.Increment(ref _frames);
                var remaining = interval - Stopwatch.GetElapsedTime(started);
                if (remaining > TimeSpan.Zero && _stop.Token.WaitHandle.WaitOne(remaining))
                {
                    break;
                }
            }

            if (_shutdownFrame is not null)
            {
                for (var index = 0; index < 3; index++)
                {
                    _output.SendFrame(_shutdownFrame);
                    Interlocked.Increment(ref _frames);
                    Thread.Sleep(interval);
                }
            }
        }
        catch (Exception exception)
        {
            Volatile.Write(ref _error, exception);
        }
        finally
        {
            try
            {
                if (_output is IDisposable disposable) disposable.Dispose();
            }
            catch (Exception exception)
            {
                var previous = Error;
                Volatile.Write(ref _error, previous is null ? exception : new AggregateException(previous, exception));
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stop.Cancel();
        _thread.Join();
        _stop.Dispose();
    }
}
