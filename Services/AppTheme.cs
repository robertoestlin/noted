using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;

namespace Noted.Services;

/// <summary>
/// Light and dark mode. Colors are written in the code as they look in light mode; dark mode turns them
/// into matching dark ones. Brushes from <see cref="ThemeBrushes"/> follow the theme while in use, so
/// open windows change at once. Standard controls get their dark look from <c>Themes/Dark.xaml</c>.
/// </summary>
public static class AppTheme
{
    public const string Light = "Light";
    public const string Dark = "Dark";

    private static readonly Color DarkCaption = Color.FromRgb(0x23, 0x27, 0x2F);
    private static readonly Color DarkCaptionText = Color.FromRgb(0xE4, 0xE8, 0xEE);

    /// <summary>OKLab lightness in light mode and what it becomes in dark mode. White is the darkest surface,
    /// and gray text gets lighter than plain inversion would make it, to stay easy to read.</summary>
    private static readonly (double From, double To)[] LightnessCurve =
    [
        (0, .935), (.30, .86), (.52, .73), (.62, .68), (.72, .60), (.80, .46), (.90, .355), (.955, .275), (1, .232)
    ];

    private static readonly Lazy<ResourceDictionary> DarkResources = new(() =>
        new ResourceDictionary { Source = new Uri("/Noted;component/Themes/Dark.xaml", UriKind.Relative) });
    private static readonly Lazy<ResourceDictionary> LightResources = new(CreateLightResources);

    public static bool IsDark { get; private set; }

    /// <summary>Raised after the theme has changed, for colors that aren't theme brushes.</summary>
    public static event Action? Changed;

    /// <summary>Unknown and missing names mean light.</summary>
    public static string Normalize(string? name)
        => string.Equals(name?.Trim(), Dark, StringComparison.OrdinalIgnoreCase) ? Dark : Light;

    public static void Initialize()
        => EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) =>
            {
                if (IsDark && sender is Window window)
                    ApplyTitleBar(window);
            }));

    public static void Apply(string? name)
    {
        var dark = Normalize(name) == Dark;
        if (dark == IsDark)
            return;

        IsDark = dark;
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        if (dark)
            dictionaries.Add(DarkResources.Value);
        else
            dictionaries.Remove(DarkResources.Value);

        ThemeColor.RefreshAll();
        foreach (Window window in Application.Current.Windows)
            ApplyTitleBar(window);
        Changed?.Invoke();
    }

    /// <summary>Keeps a window light in dark mode. Call it before the window is shown, and use normal
    /// brushes instead of <see cref="ThemeBrushes"/> in the window.</summary>
    public static void KeepLight(Window window)
        => window.Resources.MergedDictionaries.Add(LightResources.Value);

    private static bool IsKeptLight(Window window)
        => LightResources.IsValueCreated && window.Resources.MergedDictionaries.Contains(LightResources.Value);

    /// <summary>Hides everything in Dark.xaml: empty styles bring back the normal look of the controls,
    /// and the system colors get their real values.</summary>
    private static ResourceDictionary CreateLightResources()
    {
        var light = new ResourceDictionary();
        foreach (var key in DarkResources.Value.Keys)
        {
            if (key is not string && DarkResources.Value[key] is Style style)
                light[key] = new Style(style.TargetType);
        }

        foreach (var property in typeof(SystemColors).GetProperties())
        {
            if (property.Name.EndsWith("Key", StringComparison.Ordinal)
                && property.GetValue(null) is { } key
                && DarkResources.Value.Contains(key))
            {
                light[key] = typeof(SystemColors).GetProperty(property.Name[..^3])!.GetValue(null);
            }
        }
        return light;
    }

    /// <summary>The color to show for a color picked for light mode.</summary>
    public static Color Adapt(Color color) => IsDark ? ToDark(color) : color;

    /// <summary>Like <see cref="Adapt"/>, for a background the user picks. One that is already dark is kept.</summary>
    public static Color AdaptBackground(Color color)
        => IsDark && ToOklab(color).L > .6 ? ToDark(color) : color;

    private static Color ToDark(Color color)
    {
        var (l, a, b) = ToOklab(color);
        var target = LightnessCurve[^1].To;
        for (int i = 1; i < LightnessCurve.Length; i++)
        {
            var (from, start) = LightnessCurve[i - 1];
            var (to, end) = LightnessCurve[i];
            if (l > to)
                continue;
            target = start + (end - start) * (l - from) / (to - from);
            break;
        }

        // Tinted backgrounds get a bit lighter and yellow turns towards amber, as dark yellow looks like mud.
        if (l > .8)
        {
            target += Math.Sqrt(a * a + b * b) * Math.Clamp((.42 - target) / .15, 0, 1);
            a += Math.Max(0, b) * .25;
        }

        // A hint of blue, so that grays match the control colors in Dark.xaml.
        a -= .001;
        b -= .011;

        // Less saturated until the color can be shown.
        for (var chroma = 1.0; ; chroma -= .05)
        {
            if (TryFromOklab(target, a * chroma, b * chroma, color.A, out var result) || chroma <= .05)
                return result;
        }
    }

    private static (double L, double A, double B) ToOklab(Color color)
    {
        static double Linear(byte value)
        {
            var c = value / 255.0;
            return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }

        double r = Linear(color.R), g = Linear(color.G), b = Linear(color.B);
        var l = Math.Cbrt(.4122214708 * r + .5363325363 * g + .0514459929 * b);
        var m = Math.Cbrt(.2119034982 * r + .6806995451 * g + .1073969566 * b);
        var s = Math.Cbrt(.0883024619 * r + .2817188376 * g + .6299787005 * b);
        return (.2104542553 * l + .7936177850 * m - .0040720468 * s,
            1.9779984951 * l - 2.4285922050 * m + .4505937099 * s,
            .0259040371 * l + .7827717662 * m - .8086757660 * s);
    }

    private static bool TryFromOklab(double lightness, double a, double b, byte alpha, out Color color)
    {
        var l = Math.Pow(lightness + .3963377774 * a + .2158037573 * b, 3);
        var m = Math.Pow(lightness - .1055613458 * a - .0638541728 * b, 3);
        var s = Math.Pow(lightness - .0894841775 * a - 1.2914855480 * b, 3);
        double[] linear =
        [
            4.0767416621 * l - 3.3077115913 * m + .2309699292 * s,
            -1.2684380046 * l + 2.6097574011 * m - .3413193965 * s,
            -.0041960863 * l - .7034186147 * m + 1.7076147010 * s
        ];

        static byte Encode(double value)
        {
            var c = Math.Clamp(value, 0, 1);
            c = c <= .0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - .055;
            return (byte)Math.Round(c * 255);
        }

        color = Color.FromArgb(alpha, Encode(linear[0]), Encode(linear[1]), Encode(linear[2]));
        return linear.All(value => value is >= -.001 and <= 1.001);
    }

    // ---- Title bars ----

    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmCaptionColor = 35;
    private const int DwmTextColor = 36;
    private const int DwmColorDefault = -1;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    /// <summary>Windows 10 has no caption colors and ignores those calls.</summary>
    private static void ApplyTitleBar(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return;

        var dark = IsDark && !IsKeptLight(window);

        static int ColorRef(Color color) => color.R | color.G << 8 | color.B << 16;

        Set(DwmUseImmersiveDarkMode, dark ? 1 : 0);
        Set(DwmCaptionColor, dark ? ColorRef(DarkCaption) : DwmColorDefault);
        Set(DwmTextColor, dark ? ColorRef(DarkCaptionText) : DwmColorDefault);

        void Set(int attribute, int value) => DwmSetWindowAttribute(handle, attribute, ref value, sizeof(int));
    }
}

/// <summary>A color that changes with the theme, for brushes to bind to.</summary>
internal sealed class ThemeColor : INotifyPropertyChanged
{
    private static readonly Dictionary<(Color Light, Color? Dark), ThemeColor> All = [];

    private readonly Color _light;
    private readonly Color? _dark;

    private ThemeColor(Color light, Color? dark) => (_light, _dark) = (light, dark);

    public event PropertyChangedEventHandler? PropertyChanged;

    public Color Color => AppTheme.IsDark && _dark is { } dark ? dark : AppTheme.Adapt(_light);

    /// <summary>Without a dark color, the light one is adapted.</summary>
    public static Binding BindingFor(Color light, Color? dark = null)
    {
        if (!All.TryGetValue((light, dark), out var color))
            All[(light, dark)] = color = new ThemeColor(light, dark);
        return new Binding(nameof(Color)) { Source = color, Mode = BindingMode.OneWay };
    }

    public static void RefreshAll()
    {
        foreach (var color in All.Values)
            color.PropertyChanged?.Invoke(color, new PropertyChangedEventArgs(nameof(Color)));
    }
}

/// <summary>
/// Brushes that follow the theme, named and numbered by their light mode color. They are shared, so don't
/// change them, and they can't be frozen. For the UI thread only.
/// </summary>
public static class ThemeBrushes
{
    private static readonly Dictionary<(Color Light, Color? Dark), SolidColorBrush> Cache = [];

    public static SolidColorBrush AliceBlue => For(Colors.AliceBlue);
    public static SolidColorBrush Black => For(Colors.Black);
    public static SolidColorBrush DarkBlue => For(Colors.DarkBlue);
    public static SolidColorBrush DarkGoldenrod => For(Colors.DarkGoldenrod);
    public static SolidColorBrush DarkGray => For(Colors.DarkGray);
    public static SolidColorBrush DarkGreen => For(Colors.DarkGreen);
    public static SolidColorBrush DarkOrange => For(Colors.DarkOrange);
    public static SolidColorBrush DarkSlateGray => For(Colors.DarkSlateGray);
    public static SolidColorBrush DimGray => For(Colors.DimGray);
    public static SolidColorBrush Firebrick => For(Colors.Firebrick);
    public static SolidColorBrush ForestGreen => For(Colors.ForestGreen);
    public static SolidColorBrush Gainsboro => For(Colors.Gainsboro);
    public static SolidColorBrush Gray => For(Colors.Gray);
    public static SolidColorBrush IndianRed => For(Colors.IndianRed);
    public static SolidColorBrush LightGray => For(Colors.LightGray);
    public static SolidColorBrush MediumSeaGreen => For(Colors.MediumSeaGreen);
    public static SolidColorBrush SeaGreen => For(Colors.SeaGreen);
    public static SolidColorBrush SteelBlue => For(Colors.SteelBlue);
    public static SolidColorBrush White => For(Colors.White);
    public static SolidColorBrush WhiteSmoke => For(Colors.WhiteSmoke);

    public static SolidColorBrush Rgb(byte r, byte g, byte b) => For(Color.FromRgb(r, g, b));

    /// <summary>Give a dark color only when the adapted light one won't do.</summary>
    public static SolidColorBrush For(Color light, Color? dark = null)
    {
        if (Cache.TryGetValue((light, dark), out var brush))
            return brush;

        brush = new SolidColorBrush();
        BindingOperations.SetBinding(brush, SolidColorBrush.ColorProperty, ThemeColor.BindingFor(light, dark));
        return Cache[(light, dark)] = brush;
    }

    public static Pen Pen(Color light, double thickness) => new(For(light), thickness);

    public static GradientStop GradientStop(Color light, double offset) => GradientStop(light, null, offset);

    public static GradientStop GradientStop(Color light, Color? dark, double offset)
    {
        var stop = new GradientStop { Offset = offset };
        BindingOperations.SetBinding(stop, System.Windows.Media.GradientStop.ColorProperty, ThemeColor.BindingFor(light, dark));
        return stop;
    }
}

/// <summary><c>{services:ThemeBrush #F0F0F0}</c> in XAML gives <see cref="ThemeBrushes.For"/>.</summary>
[MarkupExtensionReturnType(typeof(Brush))]
public sealed class ThemeBrushExtension(string color) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider)
        => ThemeBrushes.For((Color)ColorConverter.ConvertFromString(color));
}
