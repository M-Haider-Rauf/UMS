using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace UniversityManagementSystem;

internal static class UiTheme
{
    private const uint GetClientAreaAnimation = 0x1042;
    private static readonly TimeSpan Micro = TimeSpan.FromMilliseconds(180);
    private static readonly Easing Ease = new SplineEasing { X1 = 0.16, Y1 = 1, X2 = 0.3, Y2 = 1 };

    public static void Install(Application app)
    {
        var fluent = new FluentTheme();
        fluent.Palettes[ThemeVariant.Light] = new ColorPaletteResources { Accent = Color.Parse("#DE2454") };
        app.Styles.Add(fluent);

        ApplyResources(app.Resources);
        StyleButtons(app.Styles);
        StyleFields(app.Styles);
    }

    private static void ApplyResources(IResourceDictionary resources)
    {
        void Set(object value, params string[] keys)
        {
            foreach (var key in keys)
                resources[key] = value;
        }

        Set(Ui.ControlRadius, "ControlCornerRadius");
        Set(Ui.WellRadius, "OverlayCornerRadius");
        Set(new Thickness(1.5), "TextControlBorderThemeThicknessFocused");
        Set(new Thickness(6), "ComboBoxDropdownBorderPadding");
        Set(1d, "TextControlPlaceholderOpacity");

        // Keep Fluent's templates and map their interaction states to the app palette.
        Set(Ui.Sheet, "ButtonBackground", "AccentButtonForeground", "AccentButtonForegroundPointerOver",
            "AccentButtonForegroundPressed", "TextControlBackgroundFocused", "ComboBoxDropDownBackground", "ToolTipBackground",
            "SystemControlFocusVisualSecondaryBrush");
        Set(Ui.Raised, "TextControlBackground", "ComboBoxBackground", "ButtonBackgroundPointerOver",
            "ButtonBackgroundDisabled", "AccentButtonBackgroundDisabled", "TextControlBackgroundDisabled",
            "ComboBoxBackgroundDisabled", "ComboBoxItemBackgroundDisabled", "ComboBoxItemBackgroundSelectedDisabled");
        Set(Ui.Active, "ButtonBackgroundPressed", "TextControlBackgroundPointerOver",
            "ComboBoxBackgroundPointerOver", "ComboBoxItemBackgroundPointerOver");
        Set(Ui.Ground, "ComboBoxBackgroundPressed", "ComboBoxItemBackgroundPressed");
        Set(Ui.Border, "ButtonBorderBrush", "ButtonBorderBrushPointerOver", "ButtonBorderBrushPressed",
            "ButtonBorderBrushDisabled", "AccentButtonBorderBrushDisabled",
            "TextControlBorderBrush", "TextControlBorderBrushDisabled", "ComboBoxBorderBrush",
            "ComboBoxBorderBrushDisabled", "ComboBoxDropDownBorderBrush", "ToolTipBorderBrush");
        Set(Ui.Rule, "TextControlBorderBrushPointerOver", "ComboBoxBorderBrushPointerOver",
            "ScrollBarPanningThumbBackground", "ScrollBarThumbBackgroundColor");
        Set(Brushes.Transparent, "AccentButtonBorderBrush", "AccentButtonBorderBrushPointerOver", "AccentButtonBorderBrushPressed",
            "ComboBoxBackgroundUnfocused", "ComboBoxBackgroundBorderBrushUnfocused",
            "ComboBoxItemBorderBrushPointerOver", "ComboBoxItemBorderBrushPressed",
            "ComboBoxItemBorderBrushSelected", "ComboBoxItemBorderBrushSelectedPointerOver", "ComboBoxItemBorderBrushSelectedPressed");
        Set(Ui.Ink, "ButtonForeground", "ButtonForegroundPointerOver", "ButtonForegroundPressed", "ToolTipForeground",
            "TextControlForeground", "TextControlForegroundPointerOver", "TextControlForegroundFocused",
            "TextControlBorderBrushFocused", "ComboBoxForeground", "ComboBoxForegroundFocused",
            "ComboBoxForegroundFocusedPressed", "ComboBoxBackgroundBorderBrushFocused", "ComboBoxBorderBrushPressed",
            "ComboBoxItemForeground", "ComboBoxItemForegroundPointerOver", "ComboBoxItemForegroundPressed",
            "SystemControlFocusVisualPrimaryBrush");
        Set(Ui.Muted, "TextControlPlaceholderForeground", "ComboBoxPlaceHolderForeground", "ComboBoxDropDownGlyphForeground",
            "ComboBoxDropDownGlyphForegroundFocused", "ComboBoxDropDownGlyphForegroundFocusedPressed",
            "ButtonForegroundDisabled", "AccentButtonForegroundDisabled", "TextControlForegroundDisabled",
            "ComboBoxForegroundDisabled", "ComboBoxDropDownGlyphForegroundDisabled",
            "ComboBoxItemForegroundDisabled", "ComboBoxItemForegroundSelectedDisabled", "ScrollBarThumbFillPressed");
        Set(Ui.MutedOnDark, "ScrollBarThumbFillPointerOver");
        Set(Ui.Accent, "AccentButtonBackground");
        Set(Ui.AccentHover, "AccentButtonBackgroundPointerOver", "AccentButtonBackgroundPressed",
            "ComboBoxItemForegroundSelected", "ComboBoxItemForegroundSelectedPointerOver", "ComboBoxItemForegroundSelectedPressed");
        Set(Ui.AccentSoft, "TextControlSelectionHighlightColor",
            "ComboBoxItemBackgroundSelected", "ComboBoxItemBackgroundSelectedPointerOver", "ComboBoxItemBackgroundSelectedPressed");
        Set(Ui.DangerStroke, "SystemControlErrorTextForegroundBrush");
    }

    private static void StyleButtons(Styles styles)
    {
        styles.Add(new Style(x => x.OfType<Button>().Class("action"))
        {
            Setters =
            {
                new Setter(TemplatedControl.FontFamilyProperty, Ui.BodyFont),
                new Setter(TemplatedControl.FontSizeProperty, 13d),
                new Setter(TemplatedControl.FontWeightProperty, FontWeight.SemiBold),
                new Setter(Animatable.TransitionsProperty, new Transitions
                {
                    new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Micro, Easing = Ease }
                })
            }
        });

        styles.Add(new Style(x => ButtonFace(x.OfType<Button>().Class("action")))
        {
            Setters =
            {
                new Setter(Animatable.TransitionsProperty, new Transitions
                {
                    new BrushTransition { Property = ContentPresenter.BackgroundProperty, Duration = Micro, Easing = Ease },
                    new BoxShadowsTransition { Property = ContentPresenter.BoxShadowProperty, Duration = Micro, Easing = Ease }
                })
            }
        });

        styles.Add(new Style(x => ButtonFace(x.OfType<Button>().Class("action").Class("accent").Class(":pointerover").Not(y => y.Class(":disabled"))))
        {
            Setters = { new Setter(ContentPresenter.BoxShadowProperty, Ui.AccentShadow) }
        });

        AddButtonFace(styles, "quiet", Brushes.Transparent);
        AddButtonFace(styles, "quiet", Ui.Active, ":pointerover");
        AddButtonFace(styles, "quiet", Ui.Ground, ":pressed");
        AddButtonFace(styles, "well", Ui.Raised);
        AddButtonFace(styles, "well", Ui.Active, ":pointerover", shadow: Ui.HoverShadow);
        AddButtonFace(styles, "well", Ui.Ground, ":pressed", shadow: Ui.TileShadow);
        AddButtonFace(styles, "selected-navigation", Ui.AccentSoft);
        AddButtonFace(styles, "selected-navigation", Ui.AccentSoft, ":pointerover");
        AddButtonFace(styles, "selected-navigation", Ui.AccentSoft, ":pressed");
        AddButtonFace(styles, "destructive", Ui.AccentSoft, foreground: Ui.Danger, border: Ui.AccentStroke);
        AddButtonFace(styles, "destructive", Ui.AccentSoft, ":pointerover", foreground: Ui.Danger, border: Ui.DangerStroke);
        AddButtonFace(styles, "destructive", Ui.AccentSoft, ":pressed", foreground: Ui.Danger, border: Ui.DangerStroke);
        AddButtonFace(styles, "destructive", Ui.Raised, ":disabled", foreground: Ui.Muted, border: Ui.Border);

        var allowLift = OperatingSystem.IsWindows() && SystemParametersInfo(GetClientAreaAnimation, 0, out var enabled, 0) && enabled;
        if (allowLift)
        {
            styles.Add(new Style(x => x.OfType<Button>().Class("action").Class(":pointerover").Not(y => y.Class(":pressed")).Not(y => y.Class(":disabled")))
            {
                Setters = { new Setter(Visual.RenderTransformProperty, TransformOperations.Parse("translateY(-1px)")) }
            });
        }
        else
        {
            styles.Add(new Style(x => x.OfType<Button>().Class("action").Class(":pressed"))
            {
                Setters = { new Setter(Visual.RenderTransformProperty, TransformOperations.Parse("none")) }
            });
        }
    }

    private static Selector ButtonFace(Selector selector)
        => selector.Template().OfType<ContentPresenter>().Name("PART_ContentPresenter");

    private static void AddButtonFace(Styles styles, string variant, IBrush background, string? state = null,
        IBrush? foreground = null, IBrush? border = null, BoxShadows? shadow = null)
    {
        var style = new Style(x =>
        {
            var button = x.OfType<Button>().Class(variant);
            return ButtonFace(state is null ? button : button.Class(state));
        });
        style.Setters.Add(new Setter(ContentPresenter.BackgroundProperty, background));
        if (foreground is not null)
            style.Setters.Add(new Setter(ContentPresenter.ForegroundProperty, foreground));
        if (border is not null)
            style.Setters.Add(new Setter(ContentPresenter.BorderBrushProperty, border));
        if (shadow is not null)
            style.Setters.Add(new Setter(ContentPresenter.BoxShadowProperty, shadow.Value));
        styles.Add(style);
    }

    private static void StyleFields(Styles styles)
    {
        foreach (var type in new[] { typeof(TextBox), typeof(ComboBox), typeof(ComboBoxItem) })
        {
            styles.Add(new Style(x => x.OfType(type))
            {
                Setters =
                {
                    new Setter(TemplatedControl.FontFamilyProperty, Ui.BodyFont),
                    new Setter(TemplatedControl.FontSizeProperty, 16d),
                    new Setter(TemplatedControl.FontWeightProperty, FontWeight.Medium),
                    new Setter(TemplatedControl.CornerRadiusProperty, Ui.ControlRadius)
                }
            });
        }
        styles.Add(new Style(x => x.OfType<ComboBox>().Class(":focus").Template().OfType<Border>().Name("HighlightBackground"))
        {
            Setters =
            {
                new Setter(Visual.IsVisibleProperty, true),
                new Setter(Border.BorderBrushProperty, Ui.Ink),
                new Setter(Border.BorderThicknessProperty, new Thickness(1.5))
            }
        });
        styles.Add(new Style(x => x.OfType<ComboBoxItem>())
        {
            Setters = { new Setter(TemplatedControl.PaddingProperty, new Thickness(10, 8)) }
        });
        styles.Add(new Style(x => x.OfType<ToolTip>())
        {
            Setters = { new Setter(TemplatedControl.FontFamilyProperty, Ui.BodyFont) }
        });
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, [MarshalAs(UnmanagedType.Bool)] out bool value, uint flags);
}
