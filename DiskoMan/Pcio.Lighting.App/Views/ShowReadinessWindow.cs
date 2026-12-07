using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Pcio.Lighting.App.Controls;
using Pcio.Lighting.Engine.Services;

namespace Pcio.Lighting.App.Views;

public sealed class ShowReadinessWindow : Window
{
    private readonly ListBox _issues = new() { Background = new SolidColorBrush(Color.FromRgb(17, 23, 34)), Foreground = Brushes.White };
    public ShowReadinessIssue? SelectedIssue { get; private set; }

    public ShowReadinessWindow(IReadOnlyList<ShowReadinessIssue> issues)
    {
        Title = "Show readiness - offline"; Width = 900; Height = 650; MinWidth = 600; MinHeight = 400;
        Background = new SolidColorBrush(Color.FromRgb(13, 17, 25)); Foreground = Brushes.White;
        PointerMonitorPlacement.Configure(this);
        var root = new DockPanel { Margin = new Thickness(18) }; Content = root;
        var header = new StackPanel(); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        header.Children.Add(new TextBlock { Text = "SHOW READINESS · OFFLINE", FontSize = 19, FontWeight = FontWeights.Bold });
        header.Children.Add(new TextBlock { Text = "Checks the current draft and current rig patch. This is not a hardware safety certification; playback is not available. Select an issue and choose Show on diagram.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray, Margin = new Thickness(0, 5, 0, 8) });
        header.Children.Add(new TextBlock { Text = $"{issues.Count(issue => issue.Severity == ShowIssueSeverity.Error)} errors · {issues.Count(issue => issue.Severity == ShowIssueSeverity.Warning)} warnings" + (issues.Count == 0 ? " · No issues detected by these checks." : ""), Margin = new Thickness(0, 0, 0, 8) });
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var navigate = new Button { Content = "SHOW ON DIAGRAM", Margin = new Thickness(0, 0, 8, 0), IsEnabled = false };
        navigate.Click += (_, _) => Navigate(); footer.Children.Add(navigate);
        var close = new Button { Content = "CLOSE", IsCancel = true }; footer.Children.Add(close);
        _issues.ItemsSource = issues; _issues.SelectionChanged += (_, _) => navigate.IsEnabled = _issues.SelectedItem is ShowReadinessIssue { StateId: not null } or ShowReadinessIssue { TransitionId: not null };
        _issues.MouseDoubleClick += (_, e) => { if (_issues.SelectedItem is ShowReadinessIssue { StateId: not null } or ShowReadinessIssue { TransitionId: not null }) { Navigate(); e.Handled = true; } };
        ScrollViewer.SetHorizontalScrollBarVisibility(_issues, ScrollBarVisibility.Disabled);
        var template = new DataTemplate();
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(ShowReadinessIssue.Display)));
        text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        template.VisualTree = text; _issues.ItemTemplate = template;
        root.Children.Add(_issues);
    }
    private void Navigate() { SelectedIssue = _issues.SelectedItem as ShowReadinessIssue; DialogResult = true; }
}
