using System.Collections.ObjectModel;

namespace Pcio.Lighting.Core.Domain;

public sealed class FixtureChannelState : ObservableModel
{
    private readonly Action<FixtureChannelState, int> _onValueChanged;
    private int _value;

    public FixtureChannelState(DmxChannelDefinition definition, Action<FixtureChannelState, int> onValueChanged)
    {
        Definition = definition;
        _value = definition.DefaultValue;
        _onValueChanged = onValueChanged;
    }

    public DmxChannelDefinition Definition { get; }
    public int Offset => Definition.Offset;
    public string Name => Definition.Name;
    public string Description => Definition.Description;

    public int Value
    {
        get => _value;
        set
        {
            var clamped = Math.Clamp(value, Definition.Minimum, Definition.Maximum);
            if (SetProperty(ref _value, clamped))
            {
                OnPropertyChanged(nameof(ValueDescription));
                _onValueChanged(this, clamped);
            }
        }
    }

    public string ValueDescription => Definition.Describe(Value);
}

public sealed class FixtureInstance : ObservableModel
{
    private FixtureProfile _profile;
    private int _startAddress;
    private string _summary = string.Empty;
    private string _previewColor = "#000000";

    public FixtureInstance(string id, string name, FixtureProfile profile, int startAddress)
    {
        Id = id;
        Name = name;
        _profile = profile;
        _startAddress = startAddress;
        Channels = new ObservableCollection<FixtureChannelState>();
    }

    public string Id { get; }
    public string Name { get; }
    public FixtureProfile Profile
    {
        get => _profile;
        internal set => SetProperty(ref _profile, value);
    }

    public int StartAddress
    {
        get => _startAddress;
        internal set => SetProperty(ref _startAddress, value);
    }

    public int ChannelCount => Profile.ChannelCount;
    public int EndAddress => StartAddress + ChannelCount - 1;
    public string AddressRange => $"DMX {StartAddress:000}–{EndAddress:000}";
    public string ModelLine => $"{Profile.Manufacturer} {Profile.Model} · {Profile.Mode}";
    public string Summary
    {
        get => _summary;
        internal set => SetProperty(ref _summary, value);
    }

    public string PreviewColor
    {
        get => _previewColor;
        internal set => SetProperty(ref _previewColor, value);
    }

    public ObservableCollection<FixtureChannelState> Channels { get; }

    internal void NotifyProfileChanged()
    {
        OnPropertyChanged(nameof(ChannelCount));
        OnPropertyChanged(nameof(EndAddress));
        OnPropertyChanged(nameof(AddressRange));
        OnPropertyChanged(nameof(ModelLine));
    }
}
