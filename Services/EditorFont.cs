using System.Collections.Concurrent;
using System.Windows.Media;

namespace Noted.Services;

/// <summary>
/// The default editor font, and the fonts packed inside Noted so they work without being installed.
/// </summary>
public static class EditorFont
{
    /// <summary>Packed as resources from <c>Assets/Fonts/SourceCodePro</c>, in all weights.</summary>
    private const string PackedFamily = "Source Code Pro";
    private const string PackedFamilyPath = "/Noted;component/Assets/Fonts/SourceCodePro/#" + PackedFamily;

    public const string DefaultFamily = PackedFamily;
    public const double DefaultSize = 15;
    public const int DefaultWeight = 500;

    private static readonly ConcurrentDictionary<string, FontFamily> Families = new();

    /// <summary>
    /// Turns the font setting (one name, or several separated by commas) into a font family.
    /// The packed font is used even if it is installed, since an installation may lack some weights.
    /// </summary>
    public static FontFamily Resolve(string setting)
        => Families.GetOrAdd(setting, static names =>
        {
            var parts = names.Split(',').Select(part => part.Trim()).ToArray();
            if (!parts.Contains(PackedFamily, StringComparer.OrdinalIgnoreCase))
                return new FontFamily(names);

            var resolved = parts.Select(part =>
                string.Equals(part, PackedFamily, StringComparison.OrdinalIgnoreCase) ? PackedFamilyPath : part);
            return new FontFamily(new Uri("pack://application:,,,/"), string.Join(", ", resolved));
        });
}
