using System.IO;

namespace Noted.Services;

/// <summary>
/// Where Noted keeps its notes and settings. Start with <c>--data &lt;folder&gt;</c> to use another folder,
/// so a test copy never touches the real notes.
/// </summary>
public static class DataFolder
{
    internal const string OptionName = "--data";
    private const string DefaultPath = @"c:\tools\backup\noted";

    private static readonly (string Folder, bool IsCustom, string? Error) Resolved =
        Resolve(Environment.GetCommandLineArgs().Skip(1).ToArray());

    public static string Current => Resolved.Folder;

    public static bool IsCustom => Resolved.IsCustom;

    /// <summary>Set when <c>--data</c> was given without a usable folder. Noted must not start then,
    /// since it would open the real notes instead.</summary>
    public static string? Error => Resolved.Error;

    private static (string Folder, bool IsCustom, string? Error) Resolve(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            string? value;
            if (string.Equals(args[i], OptionName, StringComparison.OrdinalIgnoreCase))
                value = i + 1 < args.Length ? args[i + 1] : null;
            else if (args[i].StartsWith(OptionName + "=", StringComparison.OrdinalIgnoreCase))
                value = args[i][(OptionName.Length + 1)..];
            else
                continue;

            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
                return (DefaultPath, false, $"{OptionName} needs a full folder path, for example {OptionName} C:\\temp\\noted-test");

            return (Path.GetFullPath(value), true, null);
        }

        return (DefaultPath, false, null);
    }
}
