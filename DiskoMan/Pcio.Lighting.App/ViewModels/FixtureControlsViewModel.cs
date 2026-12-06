using System.Windows;
using System.Windows.Media;
using Pcio.Lighting.Core.Domain;
using Pcio.Lighting.Engine.Services;

namespace Pcio.Lighting.App.ViewModels;

public sealed class FixtureControlsViewModel(DmxOutputCoordinator engine) : ObservableModel
{
    private FixtureInstance? _fixture;
    private FixtureProfile? _profile;
    private bool _refreshing;

    public bool HasDimmer => Dimmer is not null;
    public bool HasRgb => _fixture?.Profile.RedOffset is not null;
    public bool HasMovement => _fixture?.Profile.PanOffset is not null && _fixture.Profile.TiltOffset is not null;
    public bool HasColourWheel => _fixture?.Profile.ColourWheelOffset is not null;
    public FixtureChannelState? Dimmer => _fixture?.Profile.DimmerOffset is { } offset ? _fixture.Channels[offset] : null;
    public IReadOnlyList<Color> ColourPresets { get; } = [Colors.Red, Colors.Lime, Colors.Blue, Colors.Yellow, Colors.Cyan, Colors.Magenta, Colors.White, Colors.Black];
    public IReadOnlyList<DmxValueRange> WheelOptions => _fixture?.Profile.ColourWheelOffset is { } offset ? _fixture.Profile.Channels[offset].Ranges : [];

    public Color Colour
    {
        get => HasRgb ? Color.FromRgb((byte)_fixture!.Channels[_fixture.Profile.RedOffset!.Value].Value,
            (byte)_fixture.Channels[_fixture.Profile.GreenOffset!.Value].Value, (byte)_fixture.Channels[_fixture.Profile.BlueOffset!.Value].Value) : Colors.Black;
        set
        {
            if (_refreshing || !HasRgb) return;
            engine.SetChannelValues(_fixture!, new Dictionary<int, int>
            {
                [_fixture!.Profile.RedOffset!.Value] = value.R,
                [_fixture.Profile.GreenOffset!.Value] = value.G,
                [_fixture.Profile.BlueOffset!.Value] = value.B
            });
        }
    }

    public string ColourLabel => $"{Colour}  RGB {Colour.R}, {Colour.G}, {Colour.B}";

    public Point Position
    {
        get => HasMovement ? new Point(ReadAxis(_fixture!.Profile.PanOffset!.Value), ReadAxis(_fixture.Profile.TiltOffset!.Value)) : new Point();
        set
        {
            if (_refreshing || !HasMovement) return;
            if (!double.IsFinite(value.X) || !double.IsFinite(value.Y)) throw new ArgumentOutOfRangeException(nameof(value));
            var values = new Dictionary<int, int>();
            WriteAxis(values, _fixture!.Profile.PanOffset!.Value, value.X);
            WriteAxis(values, _fixture.Profile.TiltOffset!.Value, value.Y);
            engine.SetChannelValues(_fixture, values);
        }
    }

    public double Pan { get => Position.X; set => Position = new Point(value, Position.Y); }
    public double Tilt { get => Position.Y; set => Position = new Point(Position.X, value); }
    public string PositionLabel => $"Pan {Pan:P1} / Tilt {Tilt:P1}";
    public Point MovementFineStep => HasMovement
        ? new Point(AxisFineStep(_fixture!.Profile.PanOffset!.Value), AxisFineStep(_fixture.Profile.TiltOffset!.Value))
        : new Point(1d / 255, 1d / 255);
    public string MovementResolution => HasMovement && (_fixture!.Profile.Channels[_fixture.Profile.PanOffset!.Value].FineOffset.HasValue
        || _fixture.Profile.Channels[_fixture.Profile.TiltOffset!.Value].FineOffset.HasValue) ? "Coarse + fine DMX positioning" : "8-bit DMX positioning";

    public DmxValueRange? SelectedWheelRange
    {
        get => _fixture?.Profile.ColourWheelOffset is { } offset
            ? WheelOptions.FirstOrDefault(range => _fixture.Channels[offset].Value >= range.Minimum && _fixture.Channels[offset].Value <= range.Maximum) : null;
        set
        {
            if (_refreshing || value is null || !WheelOptions.Contains(value) || _fixture?.Profile.ColourWheelOffset is not { } offset) return;
            engine.SetChannelValues(_fixture, new Dictionary<int, int> { [offset] = value.Minimum });
        }
    }

    public void Refresh(FixtureInstance? fixture)
    {
        _refreshing = true;
        try
        {
            var profileChanged = _profile != fixture?.Profile || _fixture != fixture;
            _fixture = fixture;
            _profile = fixture?.Profile;
            // Scene recall rebuilds channel states even when the profile identity is unchanged.
            OnPropertyChanged(nameof(Dimmer));
            OnPropertyChanged(nameof(HasDimmer));
            OnPropertyChanged(nameof(HasRgb));
            OnPropertyChanged(nameof(HasMovement));
            OnPropertyChanged(nameof(HasColourWheel));
            if (profileChanged) OnPropertyChanged(nameof(WheelOptions));
            OnPropertyChanged(nameof(Colour));
            OnPropertyChanged(nameof(ColourLabel));
            OnPropertyChanged(nameof(Position));
            OnPropertyChanged(nameof(Pan));
            OnPropertyChanged(nameof(Tilt));
            OnPropertyChanged(nameof(PositionLabel));
            OnPropertyChanged(nameof(MovementResolution));
            OnPropertyChanged(nameof(MovementFineStep));
            OnPropertyChanged(nameof(SelectedWheelRange));
        }
        finally { _refreshing = false; }
    }

    private double AxisFineStep(int offset)
    {
        var definition = _fixture!.Profile.Channels[offset];
        var span = definition.Maximum - definition.Minimum;
        if (definition.FineOffset is { } fine)
        {
            var fineDefinition = _fixture.Profile.Channels[fine];
            span = span * 256 + fineDefinition.Maximum - fineDefinition.Minimum;
        }
        return span == 0 ? 0 : 1d / span;
    }

    private double ReadAxis(int offset)
    {
        var channel = _fixture!.Channels[offset];
        var minimum = channel.Definition.Minimum;
        var maximum = channel.Definition.Maximum;
        var value = channel.Value;
        if (channel.Definition.FineOffset is { } fine)
        {
            var fineChannel = _fixture.Channels[fine];
            minimum = minimum * 256 + fineChannel.Definition.Minimum;
            maximum = maximum * 256 + fineChannel.Definition.Maximum;
            value = value * 256 + fineChannel.Value;
        }
        return maximum == minimum ? 0 : (value - minimum) / (double)(maximum - minimum);
    }

    private void WriteAxis(Dictionary<int, int> values, int offset, double fraction)
    {
        var definition = _fixture!.Channels[offset].Definition;
        var minimum = definition.Minimum;
        var maximum = definition.Maximum;
        if (definition.FineOffset is { } fine)
        {
            minimum = minimum * 256 + _fixture.Channels[fine].Definition.Minimum;
            maximum = maximum * 256 + _fixture.Channels[fine].Definition.Maximum;
            var combined = (int)Math.Round(minimum + Math.Clamp(fraction, 0, 1) * (maximum - minimum));
            values[offset] = combined >> 8;
            values[fine] = combined & 255;
        }
        else values[offset] = (int)Math.Round(minimum + Math.Clamp(fraction, 0, 1) * (maximum - minimum));
    }
}
