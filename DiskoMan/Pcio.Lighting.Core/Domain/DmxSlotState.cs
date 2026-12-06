namespace Pcio.Lighting.Core.Domain;

public sealed class DmxSlotState : ObservableModel
{
    private byte _value;

    public DmxSlotState(int address) => Address = address;

    public int Address { get; }
    public byte Value
    {
        get => _value;
        internal set => SetProperty(ref _value, value);
    }
}
