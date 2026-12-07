using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Pcio.Lighting.App.Controls;
using Pcio.Lighting.App.ViewModels;
using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.App.Views;

public sealed class ShowTransitionEditorWindow : Window
{
    private readonly ShowTransitionEditorViewModel _editor;
    private readonly ComboBox _source = new() { DisplayMemberPath = "Name" };
    private readonly ComboBox _destination = new() { DisplayMemberPath = "Name" };
    private readonly ComboBox _trigger = new() { ItemsSource = Enum.GetValues<ShowTrigger>() };
    private readonly TextBox _title = new(), _duration = new(), _hold = new(), _minVisit = new(), _maxVisit = new();
    private readonly ListBox _channels = new() { Background = new SolidColorBrush(Color.FromRgb(17, 23, 34)), Foreground = Brushes.White, MinHeight = 120 };
    private readonly TextBox _from = new(), _to = new();
    private readonly ComboBox _interpolation = new() { ItemsSource = new[] { ShowInterpolation.Linear, ShowInterpolation.StepAtEnd } };
    private readonly TextBlock _message = new() { Foreground = Brushes.Goldenrod, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) };
    private bool _loadingRow;
    public ShowTransition? Result { get; private set; }

    public ShowTransitionEditorWindow(ShowTransitionEditorViewModel editor)
    {
        _editor = editor;
        Title = "Transition editor - offline"; Width = 900; Height = 800; MinWidth = 680; MinHeight = 580;
        Background = new SolidColorBrush(Color.FromRgb(13, 17, 25)); Foreground = Brushes.White;
        PointerMonitorPlacement.Configure(this);
        var root = new DockPanel { Margin = new Thickness(18) };
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var cancel = new Button { Content = "CANCEL", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) }; footer.Children.Add(cancel);
        var save = new Button { Content = "SAVE TRANSITION", IsDefault = true }; save.Click += SaveClick; footer.Children.Add(save);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        root.Children.Add(scroll);
        var panel = new StackPanel(); scroll.Content = panel;
        panel.Children.Add(new TextBlock { Text = "TRANSITION · OFFLINE", FontSize = 19, FontWeight = FontWeights.Bold });
        panel.Children.Add(new TextBlock { Text = "Changes are saved to the show draft only. No show playback or hardware output is performed.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) });
        panel.Children.Add(_message);
        _source.ItemsSource = editor.States; _destination.ItemsSource = editor.States;
        _source.SelectedItem = editor.States.FirstOrDefault(state => state.Id == editor.Draft.SourceStateId);
        _destination.SelectedItem = editor.States.FirstOrDefault(state => state.Id == editor.Draft.DestinationStateId);
        _title.Text = editor.Draft.Title; _duration.Text = Format(editor.Draft.DurationSeconds); _hold.Text = Format(editor.Draft.HoldSeconds);
        _minVisit.Text = editor.Draft.MinimumVisit?.ToString(CultureInfo.CurrentCulture) ?? ""; _maxVisit.Text = editor.Draft.MaximumVisit?.ToString(CultureInfo.CurrentCulture) ?? "";
        _trigger.SelectedItem = editor.Draft.Trigger;
        AddField(panel, "SOURCE STATE", _source); AddField(panel, "DESTINATION STATE", _destination);
        AddField(panel, "TITLE", _title); AddField(panel, "TRANSITION DURATION (SECONDS)", _duration);
        AddField(panel, "TRIGGER", _trigger); AddField(panel, "TIMER STATE HOLD (SECONDS)", _hold);
        AddField(panel, "VISIT RANGE: MINIMUM (BLANK = 1)", _minVisit); AddField(panel, "VISIT RANGE: MAXIMUM (BLANK = NO LIMIT)", _maxVisit);
        panel.Children.Add(new TextBlock { Text = "Both visit fields blank means unconditional. Multiple exits require non-overlapping visit ranges. Linear is available only for known single-byte RGB/dimmer channels; other channels use StepAtEnd. Update each selected channel before choosing another. Generate differences replaces all channel rows.", Foreground = Brushes.LightGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 4) });
        var actions = new WrapPanel(); panel.Children.Add(actions);
        actions.Children.Add(Button("GENERATE DIFFERENCES", (_, _) => Generate()));
        actions.Children.Add(Button("ADD CHANNEL", (_, _) => AddChannel()));
        actions.Children.Add(Button("REMOVE CHANNEL", (_, _) => { if (_channels.SelectedItem is ShowChannelChange row) { editor.Channels.Remove(row); RefreshRows(); } }));
        panel.Children.Add(new TextBlock { Text = "CHANNEL CHANGES — fixture · channel · values · form", Margin = new Thickness(0, 10, 0, 4), FontWeight = FontWeights.Bold });
        _channels.SelectionChanged += (_, _) => LoadRow(); panel.Children.Add(_channels);
        AddField(panel, "SELECTED CHANNEL: FROM", _from); AddField(panel, "SELECTED CHANNEL: TO", _to); AddField(panel, "SELECTED CHANNEL: FORM", _interpolation);
        panel.Children.Add(Button("UPDATE SELECTED CHANNEL", (_, _) => UpdateRow()));
        Content = root;
        RefreshRows();
        try { if (editor.HasStaleEndpoints()) _message.Text = "Channel rows differ from the current state snapshots. Review them or regenerate differences."; }
        catch (InvalidDataException ex) { _message.Text = ex.Message; }
    }

    private static string Format(double value) => value.ToString("G", CultureInfo.CurrentCulture);
    private static void AddField(Panel panel, string label, Control control)
    {
        panel.Children.Add(new TextBlock { Text = label, FontSize = 10, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 8, 0, 3) });
        panel.Children.Add(control);
    }
    private static Button Button(string text, RoutedEventHandler handler)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 5, 6, 0) }; button.Click += handler; return button;
    }
    private void RefreshRows()
    {
        var selected = _channels.SelectedItem as ShowChannelChange;
        _channels.Items.Clear();
        foreach (var channel in _editor.Channels)
            _channels.Items.Add(channel);
        _channels.ItemTemplate = CreateRowTemplate();
        if (selected is not null && _editor.Channels.Contains(selected)) _channels.SelectedItem = selected;
    }
    private DataTemplate CreateRowTemplate()
    {
        var template = new DataTemplate();
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding { Converter = new ChannelDescriptionConverter(_editor) });
        template.VisualTree = text;
        return template;
    }
    private sealed class ChannelDescriptionConverter(ShowTransitionEditorViewModel editor) : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is ShowChannelChange channel ? editor.Describe(channel) : "";
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
    private void ReadFields()
    {
        if (_source.SelectedItem is not ShowState source || _destination.SelectedItem is not ShowState destination) throw new InvalidDataException("Select source and destination states.");
        if (!double.TryParse(_duration.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var duration) || !double.IsFinite(duration) || duration < 0 ||
            !double.TryParse(_hold.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var hold) || !double.IsFinite(hold) || hold < 0)
            throw new InvalidDataException("Duration and hold must be nonnegative numbers.");
        _editor.Draft.SourceStateId = source.Id; _editor.Draft.DestinationStateId = destination.Id;
        _editor.Draft.Title = _title.Text.Trim(); _editor.Draft.DurationSeconds = duration; _editor.Draft.HoldSeconds = hold;
        _editor.Draft.Trigger = _trigger.SelectedItem is ShowTrigger trigger ? trigger : throw new InvalidDataException("Select a trigger.");
        _editor.Draft.MinimumVisit = ParseVisit(_minVisit.Text); _editor.Draft.MaximumVisit = ParseVisit(_maxVisit.Text);
    }
    private static int? ParseVisit(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (!int.TryParse(text, out var value) || value < 1) throw new InvalidDataException("Visit limits must be positive integers or blank.");
        return value;
    }
    private void Generate()
    {
        if (_editor.Channels.Count > 0 && MessageBox.Show(this, "Replace all channel rows with differences from the selected states?", "Generate differences", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try { ReadFields(); _editor.PopulateDifferences(); RefreshRows(); _message.Text = "Differences regenerated from the states."; }
        catch (InvalidDataException ex) { ShowError(ex.Message); }
    }
    private void ShowError(string message) { _message.Text = message; MessageBox.Show(this, message, "Transition editor", MessageBoxButton.OK, MessageBoxImage.Warning); }
    private void AddChannel()
    {
        try
        {
            ReadFields();
            var available = _editor.AvailableChannels();
            if (available.Count == 0) { _message.Text = "All compatible channels are already listed."; return; }
            var picker = new Window { Title = "Add channel", Width = 500, Height = 500, Owner = this, Background = new SolidColorBrush(Color.FromRgb(21, 27, 38)), Foreground = Brushes.White };
            PointerMonitorPlacement.Configure(picker);
            var dock = new DockPanel { Margin = new Thickness(12) }; picker.Content = dock;
            var add = new Button { Content = "ADD SELECTED CHANNEL" }; DockPanel.SetDock(add, Dock.Bottom); dock.Children.Add(add);
            var list = new ListBox { Background = new SolidColorBrush(Color.FromRgb(17, 23, 34)), Foreground = Brushes.White, ItemsSource = available, ItemTemplate = CreateRowTemplate() }; dock.Children.Add(list);
            add.Click += (_, _) => { if (list.SelectedItem is ShowChannelChange chosen) { _editor.Channels.Add(chosen); picker.DialogResult = true; } };
            picker.ShowDialog(); RefreshRows();
        }
        catch (InvalidDataException ex) { ShowError(ex.Message); }
    }
    private void LoadRow()
    {
        _loadingRow = true;
        var channel = _channels.SelectedItem as ShowChannelChange;
        _from.Text = channel?.From.ToString(CultureInfo.CurrentCulture) ?? "";
        _to.Text = channel?.To.ToString(CultureInfo.CurrentCulture) ?? "";
        _interpolation.SelectedItem = channel?.Interpolation;
        _loadingRow = false;
    }
    private bool UpdateRow()
    {
        if (_loadingRow || _channels.SelectedItem is not ShowChannelChange channel) { ShowError("Select a channel first."); return false; }
        if (!int.TryParse(_from.Text, out var from) || !int.TryParse(_to.Text, out var to) || from is < 0 or > 255 || to is < 0 or > 255 || _interpolation.SelectedItem is not ShowInterpolation mode)
        { ShowError("Enter channel values from 0 to 255 and select an available form."); return false; }
        channel.From = from; channel.To = to; channel.Interpolation = mode; RefreshRows(); _message.Text = "Channel updated."; return true;
    }
    private void SaveClick(object sender, RoutedEventArgs e)
    {
        try
        {
            ReadFields();
            if (_channels.SelectedItem is not null && !UpdateRow()) return;
            var result = _editor.ValidateAndBuild();
            if (_editor.HasStaleEndpoints() && MessageBox.Show(this, "Some channel rows differ from or omit differences between the states. Save this transition draft anyway?", "Transition endpoints", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            Result = result; DialogResult = true;
        }
        catch (InvalidDataException ex) { ShowError(ex.Message); }
    }
}
