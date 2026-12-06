using Pcio.Lighting.Core.Abstractions;

namespace Pcio.Lighting.Engine.Services;

public sealed class SimulatedDmxOutput : IDmxOutput
{
    private readonly object _sync = new();
    private byte[] _lastFrame = new byte[512];

    public long FrameCount { get; private set; }

    public byte[] LastFrame
    {
        get
        {
            lock (_sync)
            {
                return (byte[])_lastFrame.Clone();
            }
        }
    }

    public void SendFrame(ReadOnlyMemory<byte> channelValues)
    {
        if (channelValues.Length != 512)
        {
            throw new ArgumentException("A DMX universe frame must contain exactly 512 channel values.", nameof(channelValues));
        }

        lock (_sync)
        {
            _lastFrame = channelValues.ToArray();
            FrameCount++;
        }
    }
}
