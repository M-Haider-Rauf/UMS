using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace UniversityManagementSystem;

internal static class Ui
{
    public static readonly IBrush Ground = Brush("#F4F7F5");
    public static readonly IBrush Sheet = Brush("#FFFFFF");
    public static readonly IBrush Raised = Brush("#F7F9F8");
    public static readonly IBrush Active = Brush("#E8EFEB");
    public static readonly IBrush Border = Brush("#E3E9E5");
    public static readonly IBrush Rule = Brush("#EDF1EF");
    public static readonly IBrush Ink = Brush("#17211D");
    public static readonly IBrush Muted = Brush("#596760");
    public static readonly IBrush Accent = Brush("#1B6C5B");
    public static readonly IBrush AccentSoft = Brush("#E6F2ED");
    public static readonly IBrush Danger = Brush("#AD3D39");
    public static readonly IBrush DangerSoft = Brush("#FCEDEA");
    public static readonly IBrush Warning = Brush("#8A5A19");
    public static readonly IBrush WarningSoft = Brush("#FBF3E5");
    public static readonly FontFamily BodyFont = new("avares://UniversityManagementSystem/Assets/Fonts#Noto Sans");
    public static readonly FontFamily FigureFont = new("avares://UniversityManagementSystem/Assets/Fonts#Noto Mono");

    private static IBrush Brush(string color) => new SolidColorBrush(Color.Parse(color));

    public static TextBlock Text(string value, double size = 14, IBrush? color = null, FontWeight? weight = null)
        => new()
        {
            Text = value,
            FontSize = size,
            Foreground = color ?? Ink,
            FontWeight = weight ?? FontWeight.Normal,
            FontFamily = BodyFont,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };

    public static TextBlock Figure(string value, double size = 14, bool strong = false)
        => new()
        {
            Text = value,
            FontSize = size,
            Foreground = Ink,
            FontWeight = strong ? FontWeight.SemiBold : FontWeight.Normal,
            FontFamily = FigureFont,
            VerticalAlignment = VerticalAlignment.Center
        };

    public static TextBlock MutedText(string value, double size = 13)
        => Text(value, size, Muted);

    public static TextBlock PageTitle(string value)
        => Text(value, 24, Ink, FontWeight.SemiBold);

    public static TextBlock SectionTitle(string value)
        => Text(value, 16, Ink, FontWeight.SemiBold);

    public static Button Button(string label, bool primary = false, bool destructive = false)
    {
        var button = new Button
        {
            Content = label,
            Height = 40,
            MinWidth = 76,
            Padding = new Thickness(14, 0),
            CornerRadius = new CornerRadius(6),
            FontFamily = BodyFont,
            FontSize = 13,
            FontWeight = FontWeight.Medium,
            Background = destructive ? DangerSoft : primary ? Ink : Sheet,
            Foreground = destructive ? Danger : primary ? Sheet : Ink,
            BorderBrush = destructive ? DangerSoft : primary ? Ink : Border,
            BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        var restingBackground = button.Background;
        var restingBorder = button.BorderBrush;
        button.PointerEntered += (_, _) => button.Background = destructive ? DangerSoft : primary ? Brush("#28352F") : Active;
        button.PointerExited += (_, _) => button.Background = restingBackground;
        button.GotFocus += (_, _) =>
        {
            button.BorderBrush = Accent;
            button.BorderThickness = new Thickness(2);
        };
        button.LostFocus += (_, _) =>
        {
            button.BorderBrush = restingBorder;
            button.BorderThickness = new Thickness(1);
        };
        return button;
    }

    public static TextBox Input(string watermark, string? text = null)
    {
        var input = new TextBox
        {
            Text = text ?? string.Empty,
            PlaceholderText = watermark,
            Height = 40,
            Padding = new Thickness(11, 8),
            FontFamily = BodyFont,
            FontSize = 14,
            Background = Sheet,
            Foreground = Ink,
            BorderBrush = Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        input.GotFocus += (_, _) => input.BorderBrush = Accent;
        input.LostFocus += (_, _) => input.BorderBrush = Border;
        return input;
    }

    public static TextBox PasswordInput(string placeholder)
    {
        var input = Input(placeholder);
        input.PasswordChar = '●';
        input.MaxLength = 256;
        return input;
    }

    public static ComboBox Select(IEnumerable<Choice> choices, string? selectedId = null, bool allowEmpty = false)
    {
        var combo = new ComboBox
        {
            Height = 40,
            Padding = new Thickness(8, 4),
            FontFamily = BodyFont,
            FontSize = 14,
            Background = Sheet,
            Foreground = Ink,
            BorderBrush = Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        combo.GotFocus += (_, _) => combo.BorderBrush = Accent;
        combo.LostFocus += (_, _) => combo.BorderBrush = Border;

        if (allowEmpty)
            combo.Items.Add(new ComboBoxItem { Content = "Unassigned", Tag = "" });
        foreach (var choice in choices)
            combo.Items.Add(new ComboBoxItem { Content = choice.Label, Tag = choice.Id });
        if (selectedId is not null)
        {
            for (var index = 0; index < combo.Items.Count; index++)
            {
                if ((combo.Items[index] as ComboBoxItem)?.Tag?.ToString() == selectedId)
                {
                    combo.SelectedIndex = index;
                    break;
                }
            }
        }
        if (combo.SelectedIndex < 0 && combo.Items.Count > 0)
            combo.SelectedIndex = 0;
        return combo;
    }

    public static string SelectedId(ComboBox combo)
        => (combo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? string.Empty;

    public static Border Card(Control content, Thickness? padding = null)
        => new()
        {
            Child = content,
            Padding = padding ?? new Thickness(18),
            Background = Sheet,
            BorderBrush = Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8)
        };

    public static Border Banner(string message, bool error = false)
        => new()
        {
            Child = Text(message, 13, error ? Danger : Muted),
            Padding = new Thickness(12, 10),
            Background = error ? DangerSoft : AccentSoft,
            CornerRadius = new CornerRadius(6)
        };

    public static Border Hairline()
        => new() { Height = 1, Background = Rule, HorizontalAlignment = HorizontalAlignment.Stretch };

    public static StackPanel Field(string label, Control control, string? hint = null)
    {
        var stack = new StackPanel { Spacing = 7 };
        stack.Children.Add(Text(label, 13, Ink, FontWeight.Medium));
        stack.Children.Add(control);
        if (!string.IsNullOrWhiteSpace(hint))
            stack.Children.Add(MutedText(hint, 12));
        return stack;
    }

    public static Grid Row(params (Control Control, double Width)[] items)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        foreach (var item in items)
            grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(item.Width, GridUnitType.Star)));
        for (var index = 0; index < items.Length; index++)
        {
            grid.Children.Add(items[index].Control);
            Grid.SetColumn(items[index].Control, index);
        }
        return grid;
    }

    public static StackPanel Vertical(double spacing = 14)
        => new() { Spacing = spacing };

    public static ScrollViewer Scroll(Control content)
        => new()
        {
            Content = content,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        };

    public static ScrollViewer TableScroll(Control content)
        => new()
        {
            Content = content,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };

    public static string Money(decimal value, string currency)
        => $"{currency} {value:N2}";

    public static string CurrentDate => DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
