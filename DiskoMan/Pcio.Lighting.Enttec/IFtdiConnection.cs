namespace Pcio.Lighting.Enttec;

public interface IFtdiConnection : IDisposable
{
    void Open(string serialNumber);
    void SetBreak(bool enabled);
    int Write(byte[] frame);
    uint GetPendingTransmitBytes();
}
