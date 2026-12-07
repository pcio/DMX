using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Pcio.Lighting.App.Controls;
using Pcio.Lighting.App.ViewModels;
using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.App.Views;

public sealed class ShowStateEditorWindow : Window
{
    private readonly ShowStateEditorViewModel _draft;
    private readonly TextBox _name = new();
    public ShowStateEditorWindow(ShowStateEditorViewModel draft)
    {
        _draft = draft;
        Title = "Edit show state - offline";
        Width = 850; Height = 750; MinWidth = 550; MinHeight = 450;
        PointerMonitorPlacement.Configure(this);
        Background = new SolidColorBrush(Color.FromRgb(13, 17, 25)); Foreground = Brushes.White;
        var root = new DockPanel { Margin = new Thickness(18) };
        var header = new StackPanel(); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        header.Children.Add(new TextBlock { Text = "EDIT STATE · OFFLINE", FontSize = 19, FontWeight = FontWeights.Bold });
        header.Children.Add(new TextBlock { Text = "Changes affect only this show state. Wheel adjusts a slider; Ctrl+wheel scrolls fixtures. Save state to return; live lamps are not controlled.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 8) });
        _name.Text = draft.Draft.Name; _name.Margin = new Thickness(0, 0, 0, 12); header.Children.Add(_name);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var cancel = new Button { Content = "CANCEL", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) }; footer.Children.Add(cancel);
        var save = new Button { Name = "SaveStateButton", Content = "SAVE STATE", IsDefault = true }; save.Click += SaveClick; footer.Children.Add(save);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        scroll.PreviewMouseWheel += (_, e) => ControlWheelScrolling.Handle(scroll, e, Keyboard.Modifiers);
        root.Children.Add(scroll);
        var fixtures = new StackPanel(); scroll.Content = fixtures;
        foreach (var fixture in draft.Fixtures)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            var border = new Border { Background = new SolidColorBrush(Color.FromRgb(26, 33, 45)), CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Child = panel };
            fixtures.Children.Add(border);
            panel.Children.Add(new TextBlock { Text = fixture.Name, FontSize = 15, FontWeight = FontWeights.SemiBold });
            panel.Children.Add(new TextBlock { Text = fixture.ProfileName, Foreground = Brushes.LightGray, Margin = new Thickness(0, 3, 0, 6), TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrEmpty(fixture.Warning)) panel.Children.Add(new TextBlock { Text = fixture.Warning, Foreground = Brushes.Goldenrod, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            foreach (var channel in fixture.Channels)
            {
                var group = new StackPanel { Margin = new Thickness(0, 5, 0, 7), DataContext = channel };
                panel.Children.Add(group);
                var row = new DockPanel(); group.Children.Add(row);
                var value = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 120, TextAlignment = TextAlignment.Right };
                value.SetBinding(TextBlock.TextProperty, new Binding(nameof(channel.ValueDescription))); DockPanel.SetDock(value, Dock.Right); row.Children.Add(value);
                row.Children.Add(new TextBlock { Text = channel.Name, FontWeight = FontWeights.SemiBold });
                var controls = new DockPanel(); group.Children.Add(controls);
                var edit = new Button { Content = "EDIT", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(8, 0, 0, 0), DataContext = channel };
                edit.Click += EditChannel; DockPanel.SetDock(edit, Dock.Right); controls.Children.Add(edit);
                var slider = new Slider { Minimum = channel.Definition.Minimum, Maximum = channel.Definition.Maximum, IsMoveToPointEnabled = true, DataContext = channel };
                slider.SetBinding(Slider.ValueProperty, new Binding(nameof(channel.Value)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
                slider.PreviewMouseWheel += (_, e) => SliderWheelInput.Handle(slider, e);
                slider.PreviewMouseRightButtonUp += (_, e) => { e.Handled = true; OpenChannel(channel); };
                controls.Children.Add(slider);
            }
        }
        Content = root;
    }

    private void EditChannel(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: FixtureChannelState channel }) OpenChannel(channel);
    }
    private void OpenChannel(FixtureChannelState channel) => new ChannelFunctionWindow(channel) { Owner = this }.ShowDialog();
    private void SaveClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_name.Text))
        {
            MessageBox.Show(this, "Enter a state name.", "Edit state", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _draft.Draft.Name = _name.Text.Trim();
        DialogResult = true;
    }
}
