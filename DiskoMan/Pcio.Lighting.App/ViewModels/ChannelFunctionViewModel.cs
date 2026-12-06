using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.App.ViewModels;

public sealed class ChannelFunctionViewModel : ObservableModel
{
    private readonly FixtureChannelState _channel;
    private int _value;
    private DmxValueRange? _selectedFunction;

    public ChannelFunctionViewModel(FixtureChannelState channel)
    {
        _channel = channel;
        _value = channel.Value;
        _selectedFunction = Functions.FirstOrDefault(range => _value >= range.Minimum && _value <= range.Maximum);
    }

    public string Name => _channel.Name;
    public string Description => _channel.Description;
    public IReadOnlyList<DmxValueRange> Functions => _channel.Definition.Ranges;
    public bool HasFunctions => Functions.Count > 0;
    public int Minimum => _channel.Definition.Minimum;
    public int Maximum => _channel.Definition.Maximum;
    public string ValueDescription => _channel.Definition.Describe(Value);
    public string BoundsLabel => $"DMX {Minimum} - {Maximum}";

    public int Value
    {
        get => _value;
        set
        {
            var clamped = Math.Clamp(value, Minimum, Maximum);
            if (_value == clamped) return;
            _value = clamped;
            _selectedFunction = Functions.FirstOrDefault(range => clamped >= range.Minimum && clamped <= range.Maximum);
            _channel.Value = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedFunction));
            OnPropertyChanged(nameof(ValueDescription));
        }
    }

    public DmxValueRange? SelectedFunction
    {
        get => _selectedFunction;
        set
        {
            if (value is null || !Functions.Contains(value)) return;
            if (_value < value.Minimum || _value > value.Maximum) Value = value.Minimum;
        }
    }
}
