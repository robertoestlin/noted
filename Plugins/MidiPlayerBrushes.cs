using System.Windows.Media;
using Noted.Services;

namespace Noted;

/// <summary>The colors of the MIDI player. The dark ones are its own navy look rather than the light ones
/// adapted, so both are given here. Public for <c>x:Static</c> in parsed XAML.</summary>
public static class MidiPlayerBrushes
{
    public static Brush Window { get; } = Pair("#F1F4F9", "#090F1A");
    public static Brush Dialog { get; } = Pair("#F1F4F9", "#0C1424");
    public static Brush DialogBorder { get; } = Pair("#BFCBDB", "#2A3A59");
    public static Brush Card { get; } = Gradient("#FFFFFF", "#0F172A", "#F9FBFD", "#0B1424");
    public static Brush ControlCard { get; } = Gradient("#FFFFFF", "#0E1525", "#F6F8FB", "#0A101C");
    public static Brush CardBorder { get; } = Pair("#D3DCE8", "#1F2D49");
    public static Brush Field { get; } = Pair("#FFFFFF", "#0B1424");

    public static Brush Text { get; } = Pair("#1B2638", "#FFFFFF");
    public static Brush TextSoft { get; } = Pair("#44546C", "#C1CFEA");
    public static Brush TextMuted { get; } = Pair("#55657E", "#A9B9D8");
    public static Brush TextEmpty { get; } = Pair("#5F7190", "#9DB0D0");
    public static Brush TextInfo { get; } = Pair("#5F7190", "#6F86B0");
    public static Brush TextError { get; } = Pair("#B22222", "#CD5C5C");
    public static Brush ViewedPlaylist { get; } = Pair("#1F5F96", "#9FD4FF");
    public static Brush NowPlayingCaption { get; } = Pair("#0B76B0", "#5FD4FF");
    public static Brush NowPlayingPlaylist { get; } = Pair("#0A6A9E", "#7FE0FF");

    public static Brush Button { get; } = Pair("#F7F9FC", "#121D31");
    public static Brush ButtonBorder { get; } = Pair("#BFCBDB", "#2D3F63");
    public static Brush ButtonHover { get; } = Pair("#E3ECF8", "#1D2D49");
    public static Brush ButtonHoverBorder { get; } = Pair("#8FACD3", "#4A6495");
    public static Brush ButtonPressed { get; } = Pair("#D0DFF2", "#0D1728");
    public static Brush Green { get; } = Pair("#1B7F4B", "#63EAA0");
    public static Brush GreenBorder { get; } = Pair("#5DB588", "#3D9B6A");
    public static Brush GreenFill { get; } = Pair("#E2F5EA", "#122B27");

    /// <summary>Blues like the Noted logo, from left to right.</summary>
    public static Brush GroupHeader { get; } = Gradient("#A6D3FF", "#2468D0", "#D2ECFF", "#2F98DC", 0);
    public static Brush GroupHeaderText { get; } = Pair("#12396E", "#FFFFFF");
    public static Brush Row { get; } = Pair("#80EEF3F9", "#2217243B");
    public static Brush RowHover { get; } = Pair("#DCE8F7", "#77294A7A");
    public static Brush RowPlaying { get; } = Pair("#2E4F9CFF", "#2E4F9CFF");
    public static Brush RowPlayingBorder { get; } = Pair("#2F7FE0", "#4F9CFF");
    public static Brush PlaylistSelected { get; } = Pair("#CFE1F8", "#2A4A78");
    public static Brush MenuDisabledText { get; } = Pair("#8A97A8", "#6688AA");

    public static Brush PreloadIdle { get; } = Pair("#B4C0D0", "#4A5770");
    public static Brush PreloadReady { get; } = Pair("#22A565", "#63EAA0");

    public static Brush ScrollBar { get; } = Pair("#EEF2F8", "#0D1627");
    public static Brush ScrollThumb { get; } = Pair("#A9BBD3", "#4A6A9D");
    public static Brush ScrollThumbHover { get; } = Pair("#8AA3C4", "#5E83BF");
    public static Brush ScrollThumbDrag { get; } = Pair("#6686B0", "#73A0E5");
    public static Brush ListControl { get; } = Pair("#EEF2F8", "#0D1627");
    public static Brush ListControlEdge { get; } = Pair("#D3DCE8", "#1E2B45");

    private static SolidColorBrush Pair(string light, string dark)
        => ThemeBrushes.For(Parse(light), Parse(dark));

    private static LinearGradientBrush Gradient(
        string lightStart, string darkStart, string lightEnd, string darkEnd, double angle = 90)
        => new(
            [
                ThemeBrushes.GradientStop(Parse(lightStart), Parse(darkStart), 0),
                ThemeBrushes.GradientStop(Parse(lightEnd), Parse(darkEnd), 1)
            ],
            angle);

    private static Color Parse(string color) => (Color)ColorConverter.ConvertFromString(color);
}
