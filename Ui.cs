using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace UniversityManagementSystem;

internal static class Ui
{
    public const string UniversityName = "University of Gujrat";

    public static readonly IBrush Ground = Brush("#ECEFF2");
    public static readonly IBrush Sheet = Brush("#FFFFFF");
    public static readonly IBrush Raised = Brush("#F6F8FA");
    public static readonly IBrush Active = Brush("#F3F4F6");
    public static readonly IBrush Border = Brush("#E5E7EB");
    public static readonly IBrush CoreStroke = Brush("#0A111315");
    public static readonly IBrush Rule = Brush("#D1D5DB");
    public static readonly IBrush Ink = Brush("#111315");
    public static readonly IBrush Muted = Brush("#6B7280");
    public static readonly IBrush CanvasInk = Brush("#626976");
    public static readonly IBrush MutedOnDark = Brush("#9CA3AF");
    public static readonly IBrush Accent = Brush("#DE2454");
    public static readonly IBrush AccentHover = Brush("#C71E49");
    public static readonly IBrush AccentSoft = Brush("#FCE8EE");
    public static readonly IBrush AccentStroke = Brush("#26DE2454");
    public static readonly IBrush Danger = Brush("#A91E43");
    public static readonly IBrush DangerStroke = Brush("#E42A58");
    public static readonly IBrush SuccessInk = Brush("#087451");
    public static readonly FontFamily BodyFont = new("avares://UniversityManagementSystem/Assets/Fonts#Plus Jakarta Sans");
    public static readonly CornerRadius TileRadius = new(24);
    public static readonly CornerRadius WellRadius = new(16);
    public static readonly CornerRadius ControlRadius = new(10);
    public static readonly CornerRadius PillRadius = new(9999);
    public static readonly BoxShadows TileShadow = BoxShadows.Parse("0 4 20 -2 #0A111315, 0 2 6 -1 #05111315");
    public static readonly BoxShadows HoverShadow = BoxShadows.Parse("0 10 30 -4 #14111315, 0 4 12 -2 #08111315");
    public static readonly BoxShadows AccentShadow = BoxShadows.Parse("0 8 24 -4 #47DE2454");

    private static readonly FontFeatureCollection Tabular = FontFeatureCollection.Parse("+tnum");
    private static readonly Lazy<Bitmap> UniversityLogo = new(() =>
    {
        using var stream = AssetLoader.Open(new Uri("avares://UniversityManagementSystem/Assets/logo_e.png"));
        return new Bitmap(stream);
    });
    private static readonly FuncDataTemplate<string> ChoiceTemplate = new((value, _) => new TextBlock
    {
        Text = value,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    });

    private static IBrush Brush(string color) => new SolidColorBrush(Color.Parse(color));

    public static TextBlock Text(string value, double size = 13, IBrush? color = null, FontWeight? weight = null)
        => new()
        {
            Text = value,
            FontSize = size,
            LineHeight = size switch { 10 => 12, 11 => 14, 13 => 18, 16 => 22, 24 => 30, 28 => 34, _ => double.NaN },
            Foreground = color ?? Ink,
            FontWeight = weight ?? FontWeight.Medium,
            FontFamily = BodyFont,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };

    public static TextBlock Figure(string value, double size = 13, bool strong = false, IBrush? color = null)
    {
        var text = Text(value, size, color, strong ? FontWeight.Bold : FontWeight.Medium);
        text.FontFeatures = Tabular;
        text.TextWrapping = TextWrapping.NoWrap;
        if (size == 24)
            text.LetterSpacing = -0.72;
        return text;
    }

    public static TextBlock MutedText(string value, double size = 13)
        => Text(value, size, Muted, size <= 11 ? FontWeight.SemiBold : FontWeight.Medium);

    public static TextBlock PageTitle(string value)
    {
        var title = Text(value, 28, Ink, FontWeight.SemiBold);
        title.LetterSpacing = -0.56;
        return title;
    }

    public static TextBlock SectionTitle(string value)
    {
        var title = Text(value, 16, Ink, FontWeight.SemiBold);
        title.LetterSpacing = -0.16;
        return title;
    }

    public static Button Button(string label, bool primary = false, bool destructive = false)
    {
        var button = new Button
        {
            Content = label,
            MinHeight = 40,
            MinWidth = 76,
            Padding = new Thickness(14, 8),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        button.Classes.Add("action");
        if (destructive)
            button.Classes.Add("destructive");
        else if (primary)
            button.Classes.Add("accent");
        return button;
    }

    public static TextBox Input(string watermark, string? text = null)
        => new()
        {
            Text = text ?? string.Empty,
            PlaceholderText = watermark,
            MinHeight = 42,
            Padding = new Thickness(12, 7),
            VerticalContentAlignment = VerticalAlignment.Center
        };

    public static TextBox SearchInput(string watermark)
    {
        var input = Input(watermark);
        input.CornerRadius = PillRadius;
        input.Padding = new Thickness(16, 7);
        AutomationProperties.SetName(input, watermark);
        return input;
    }

    public static TextBox PasswordInput(string placeholder)
    {
        var input = Input(placeholder);
        input.PasswordChar = '●';
        input.MaxLength = 256;
        return input;
    }

    public static ComboBoxItem ChoiceItem(string label, string id)
    {
        var item = new ComboBoxItem { Content = label, ContentTemplate = ChoiceTemplate, Tag = id };
        ToolTip.SetTip(item, label);
        return item;
    }

    public static ComboBox Select(IEnumerable<Choice> choices, string? selectedId = null, bool allowEmpty = false)
    {
        var combo = new ComboBox
        {
            MinHeight = 42,
            Padding = new Thickness(12, 6, 0, 6),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            SelectionBoxItemTemplate = ChoiceTemplate
        };
        if (allowEmpty)
            combo.Items.Add(ChoiceItem("Unassigned", ""));
        foreach (var choice in choices)
            combo.Items.Add(ChoiceItem(choice.Label, choice.Id));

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

    public static Border Card(Control? content = null, Thickness? padding = null, bool inverted = false)
        => new()
        {
            Child = content,
            Padding = padding ?? new Thickness(20),
            Background = inverted ? Ink : Sheet,
            BorderBrush = CoreStroke,
            BorderThickness = new Thickness(1),
            CornerRadius = TileRadius,
            BoxShadow = TileShadow
        };

    public static Border Well(Control content, Thickness? padding = null)
        => new()
        {
            Child = content,
            Padding = padding ?? new Thickness(16),
            Background = Raised,
            BorderBrush = CoreStroke,
            BorderThickness = new Thickness(1),
            CornerRadius = WellRadius
        };

    public static Border Banner(string message, bool error = false)
        => error
            ? new Border
            {
                Child = Text(message, 13, Danger),
                Padding = new Thickness(14, 12),
                Background = AccentSoft,
                BorderBrush = AccentStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = WellRadius
            }
            : Well(MutedText(message), new Thickness(14, 12));

    public static Border Hairline()
        => new() { Height = 1, Background = Border, HorizontalAlignment = HorizontalAlignment.Stretch };

    public static void SetDialogContent(Window window, Control body)
    {
        var content = Card(body);
        content.Margin = new Thickness(12);
        window.Background = Ground;
        window.Content = Scroll(content);
        window.Opened += (_, _) =>
        {
            if (window.Screens.ScreenFromWindow(window) is { } screen)
                window.MaxHeight = Math.Min(window.MaxHeight, screen.WorkingArea.Height / screen.Scaling - 32);
        };
    }

    public static StackPanel Identity(double logoWidth, bool stacked = false)
    {
        var logo = new Image
        {
            Source = UniversityLogo.Value,
            Width = logoWidth,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        AutomationProperties.SetName(logo, UniversityName);
        RenderOptions.SetBitmapInterpolationMode(logo, BitmapInterpolationMode.HighQuality);
        var label = MutedText("Registrar workspace", 11);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        return new StackPanel
        {
            Orientation = stacked ? Orientation.Vertical : Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = stacked ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            Spacing = 8,
            Children = { logo, label }
        };
    }

    public static TextBlock Feedback(IBrush color)
    {
        var text = Text(string.Empty, 13, color);
        text.IsVisible = false;
        text.PropertyChanged += (_, change) =>
        {
            if (change.Property == TextBlock.TextProperty)
                text.IsVisible = !string.IsNullOrEmpty(text.Text);
        };
        return text;
    }

    public static StackPanel Field(string label, Control control, string? hint = null)
    {
        var caption = Text(label, 13, Ink, FontWeight.SemiBold);
        AutomationProperties.SetLabeledBy(control, caption);
        var stack = new StackPanel { Spacing = 6, Children = { caption, control } };
        if (!string.IsNullOrWhiteSpace(hint))
            stack.Children.Add(MutedText(hint, 12));
        return stack;
    }

    public static Grid Row(params (Control Control, double Width)[] items)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        for (var index = 0; index < items.Length; index++)
        {
            var (control, width) = items[index];
            grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(width, GridUnitType.Star)));
            Grid.SetColumn(control, index);
            grid.Children.Add(control);
        }
        return grid;
    }

    public static Grid DashboardRow(Control progress, Control records)
    {
        progress.VerticalAlignment = VerticalAlignment.Top;
        records.VerticalAlignment = VerticalAlignment.Top;
        var grid = Row((progress, 1.85), (records, 1));
        grid.RowDefinitions = new RowDefinitions("Auto,Auto");
        grid.ColumnSpacing = 16;
        grid.SizeChanged += (_, args) =>
        {
            var stacked = args.NewSize.Width < 880;
            if (stacked == (Grid.GetRow(records) == 1))
                return;
            grid.ColumnSpacing = stacked ? 0 : 16;
            grid.RowSpacing = stacked ? 16 : 0;
            grid.ColumnDefinitions[1].Width = stacked ? new GridLength(0) : GridLength.Star;
            Grid.SetColumn(records, stacked ? 0 : 1);
            Grid.SetRow(records, stacked ? 1 : 0);
        };
        return grid;
    }

    public static Border FilterBar(TextBox search, Button submit, params Control[] filters)
    {
        var grid = new Grid
        {
            ColumnSpacing = 8,
            RowSpacing = 8,
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };
        var options = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, VerticalAlignment = VerticalAlignment.Center };
        foreach (var filter in filters)
            options.Children.Add(filter);
        options.Children.Add(submit);
        grid.Children.Add(search);
        Grid.SetColumn(options, 1);
        grid.Children.Add(options);
        if (filters.Length > 0)
        {
            grid.SizeChanged += (_, args) =>
            {
                var stacked = args.NewSize.Width < (filters.Length == 3 ? 780 : 500);
                if (stacked == (Grid.GetRow(options) == 1))
                    return;
                grid.ColumnSpacing = stacked ? 0 : 8;
                grid.RowDefinitions = stacked ? new RowDefinitions("Auto,Auto") : new RowDefinitions();
                Grid.SetColumn(options, stacked ? 0 : 1);
                Grid.SetRow(options, stacked ? 1 : 0);
            };
        }
        return Card(grid, new Thickness(16));
    }

    public static StackPanel Vertical(double spacing = 16)
        => new() { Spacing = spacing };

    public static ScrollViewer Scroll(Control content)
        => new()
        {
            Content = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

    public static Border Table(Control content, double minimumWidth = 0)
    {
        if (minimumWidth > 0)
        {
            var table = new Border { Child = content, Width = minimumWidth };
            var scroll = new ScrollViewer
            {
                Content = table,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                AllowAutoHide = false
            };
            // Give header and row grids the same finite measure width inside horizontal scrolling.
            scroll.SizeChanged += (_, args) => table.Width = Math.Max(minimumWidth, args.NewSize.Width);
            content = scroll;
        }
        return Well(content, new Thickness(12, 8));
    }

    public static string Money(decimal value, string currency)
        => $"{currency} {value:N2}";

    public static string CurrentDate => DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
