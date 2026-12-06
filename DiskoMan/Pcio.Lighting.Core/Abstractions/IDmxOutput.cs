namespace Pcio.Lighting.Core.Abstractions;

public interface IDmxOutput
{
    void SendFrame(ReadOnlyMemory<byte> channelValues);
}
