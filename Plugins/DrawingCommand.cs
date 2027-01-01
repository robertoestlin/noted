using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Windows;
using Noted.Services;
using Path = System.IO.Path;

namespace Noted;

/// <summary>One <c>--to</c> folder with the switches after it.</summary>
internal sealed class DrawingExportTarget
{
    /// <summary><c>null</c> means beside each drawing.</summary>
    public string? Folder { get; init; }
    public bool Svg { get; set; }
    public bool Png { get; set; } = true;
    public bool Color { get; set; } = true;
    public bool Gray { get; set; }
    public bool Print { get; set; }
}

/// <summary>The switches for editing and exporting drawings in files, without the main window.</summary>
internal sealed class DrawingCommand
{
    public const string EditSwitch = "--edit-drawing";
    public const string ExportSwitch = "--export-drawings";
    public const string ListThemesSwitch = "--list-available-drawing-themes";
    private const string ToSwitch = "--to";
    private const string TypeSwitch = "--type";
    private const string ColorSwitch = "--color";
    private const string ForSwitch = "--for";
    private const string PageSwitch = "--page";
    private const string ThemeSwitch = "--theme";
    private const string GrayscaleSwitch = "--grayscale";

    private static readonly string[] Switches =
        [EditSwitch, ExportSwitch, ListThemesSwitch, ToSwitch, TypeSwitch, ColorSwitch, ForSwitch, PageSwitch, ThemeSwitch, GrayscaleSwitch];

    public bool Edit { get; private set; }
    public bool ListThemes { get; private set; }
    public List<string> Files { get; } = [];
    public List<DrawingExportTarget> Targets { get; } = [];
    public (int WidthMm, int HeightMm)? Page { get; private set; }
    /// <summary>Theme to edit with, as the user wrote it; <c>null</c> means the one used last.</summary>
    public string? Theme { get; private set; }
    /// <summary>Whether to show the drawing in gray; <c>null</c> means as it was saved.</summary>
    public bool? Grayscale { get; private set; }

    /// <summary>Whether any of the switches is used. Noted must not open its main window then, also when
    /// the rest is wrong.</summary>
    public static bool IsRequested(IEnumerable<string> args)
        => args.Any(a => Switches.Contains(a.Split('=')[0], StringComparer.OrdinalIgnoreCase));

    /// <summary>Throws <see cref="ArgumentException"/> with an explanation when the switches can't be used.</summary>
    public static DrawingCommand Parse(IReadOnlyList<string> args)
    {
        var command = new DrawingCommand();
        var mode = "";
        for (var i = 0; i < args.Count; i++)
        {
            var name = args[i];
            string? inlineValue = null;
            var equals = name.IndexOf('=');
            if (name.StartsWith("--", StringComparison.Ordinal) && equals > 0)
                (name, inlineValue) = (name[..equals], name[(equals + 1)..]);
            name = name.ToLowerInvariant();

            string Value()
            {
                var value = inlineValue ?? (i + 1 < args.Count && !IsSwitch(args[i + 1]) ? args[++i] : "");
                return value.Trim().Length > 0 ? value.Trim() : throw new ArgumentException($"{name} needs a value.");
            }

            void SetMode()
            {
                if (mode.Length > 0)
                    throw new ArgumentException($"Use only one of {EditSwitch}, {ExportSwitch} and {ListThemesSwitch}, and only once.");
                mode = name;
            }

            switch (name)
            {
                case DataFolder.OptionName:
                    Value(); // handled by DataFolder
                    break;
                case EditSwitch:
                case ExportSwitch:
                    SetMode();
                    command.Edit = name == EditSwitch;
                    command.Files.Add(DrawingPath(Value()));
                    while (i + 1 < args.Count && !IsSwitch(args[i + 1]))
                        command.Files.Add(DrawingPath(args[++i]));
                    if (command.Edit && command.Files.Count > 1)
                        throw new ArgumentException($"{EditSwitch} takes one file.");
                    break;
                case ListThemesSwitch:
                    SetMode();
                    if (inlineValue != null)
                        throw new ArgumentException($"{ListThemesSwitch} doesn't take a value.");
                    command.ListThemes = true;
                    break;
                case ToSwitch:
                    if (command.Targets is [{ Folder: null }])
                        throw new ArgumentException($"{TypeSwitch}, {ColorSwitch} and {ForSwitch} must come after the {ToSwitch} they belong to.");
                    command.Targets.Add(new DrawingExportTarget { Folder = WindowsPath(Value()) });
                    break;
                case TypeSwitch:
                    (command.Target().Svg, command.Target().Png) = Choices(name, Value(), "svg", "png");
                    break;
                case ColorSwitch:
                    (command.Target().Color, command.Target().Gray) = Choices(name, Value(), "color", "gray");
                    break;
                case ForSwitch:
                    var (print, ebook) = Choices(name, Value(), "print", "ebook");
                    if (print && ebook)
                        throw new ArgumentException($"{ForSwitch} takes one value. Use {ToSwitch} twice to export for both print and ebook.");
                    command.Target().Print = print;
                    break;
                case PageSwitch:
                    command.Page = PageSize(Value());
                    break;
                case ThemeSwitch:
                    command.Theme = Value();
                    break;
                case GrayscaleSwitch:
                    var hasValue = inlineValue != null || (i + 1 < args.Count && !IsSwitch(args[i + 1]));
                    command.Grayscale = !hasValue || OnOrOff(name, Value());
                    break;
                default:
                    throw new ArgumentException($"Unknown switch or value: {args[i]}");
            }
        }

        if (mode.Length == 0)
            throw new ArgumentException($"Use {EditSwitch} <file>, {ExportSwitch} <files> or {ListThemesSwitch}.");
        if (command.ListThemes)
        {
            if (command.Targets.Count > 0 || command.Page != null || command.Theme != null || command.Grayscale != null)
                throw new ArgumentException($"{ListThemesSwitch} can't be combined with other drawing switches.");
            return command;
        }
        if (!command.Edit && command.Theme != null)
            throw new ArgumentException($"{ThemeSwitch} only works with {EditSwitch}. Shapes keep the look they were drawn with.");
        if (!command.Edit && command.Grayscale != null)
            throw new ArgumentException($"{GrayscaleSwitch} only works with {EditSwitch}. Use {ColorSwitch} gray to export in gray.");
        if (!command.Edit && command.Targets.Count == 0)
            command.Targets.Add(new DrawingExportTarget());
        return command;
    }

    private static bool IsSwitch(string arg) => arg.StartsWith("--", StringComparison.Ordinal);

    private DrawingExportTarget Target()
    {
        if (Targets.Count == 0)
            Targets.Add(new DrawingExportTarget());
        return Targets[^1];
    }

    private static (bool First, bool Second) Choices(string name, string value, string first, string second)
    {
        var parts = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        bool Has(string choice) => parts.Contains(choice, StringComparer.OrdinalIgnoreCase);
        var count = (Has(first) ? 1 : 0) + (Has(second) ? 1 : 0);
        if (count == 0 || parts.Distinct(StringComparer.OrdinalIgnoreCase).Count() != count)
            throw new ArgumentException($"{name} can be {first} or {second}, not \"{value}\".");
        return (Has(first), Has(second));
    }

    private static bool OnOrOff(string name, string value) => value.ToLowerInvariant() switch
    {
        "on" => true,
        "off" => false,
        _ => throw new ArgumentException($"{name} can be on or off, not \"{value}\"."),
    };

    private static (int, int) PageSize(string value)
    {
        var parts = value.ToLowerInvariant().Split('x');
        if (parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var width)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var height)
            && width is >= MainWindow.MinDrawingPageMm and <= MainWindow.MaxDrawingPageWidthMm
            && height is >= MainWindow.MinDrawingPageMm and <= MainWindow.MaxDrawingPageHeightMm)
        {
            return (width, height);
        }
        throw new ArgumentException($"{PageSwitch} needs a width and height in mm, such as 115x160. "
            + $"The smallest is {MainWindow.MinDrawingPageMm}x{MainWindow.MinDrawingPageMm} "
            + $"and the largest {MainWindow.MaxDrawingPageWidthMm}x{MainWindow.MaxDrawingPageHeightMm}.");
    }

    private static string DrawingPath(string value)
    {
        var path = WindowsPath(value);
        return string.Equals(Path.GetExtension(path), DrawingFile.Extension, StringComparison.OrdinalIgnoreCase)
            ? path
            : throw new ArgumentException($"A drawing file must end in {DrawingFile.Extension}: {value}");
    }

    /// <summary>Full path of a relative or full Windows path. A path such as /home/me would silently become
    /// C:\home\me, so it is refused.</summary>
    private static string WindowsPath(string value)
    {
        if (Path.IsPathRooted(value) && !Path.IsPathFullyQualified(value))
            throw new ArgumentException($"Not a full Windows path: {value}");
        try
        {
            return Path.GetFullPath(value);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ArgumentException($"Not a valid path: {value}");
        }
    }
}

/// <summary>What happened to one drawing.</summary>
internal sealed class DrawingCommandResult
{
    public required string File { get; init; }
    /// <summary>Number of the version that was saved last; <c>null</c> when nothing was saved.</summary>
    public int? Version { get; set; }
    public List<string> Exported { get; } = [];
    public List<string> Warnings { get; } = [];
    public List<string> Errors { get; } = [];
}

/// <summary>A theme that can be used with <c>--theme</c>.</summary>
/// <param name="Default">Whether it is used when <c>--theme</c> is left out.</param>
internal sealed record DrawingThemeInfo(string Name, bool BuiltIn, bool Default);

/// <summary>Runs a <see cref="DrawingCommand"/> and answers with JSON on standard output and an exit code.</summary>
internal static class DrawingCommandRunner
{
    private const int Done = 0, Error = 1, ClosedWithoutSaving = 2, AlreadyOpen = 3;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    /// <summary>Held until the program ends, so the same drawing isn't edited in two windows.</summary>
    private static Mutex? _openFile;

    public static void Run(Application app, string[] args)
    {
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            if (DataFolder.Error != null)
                throw new ArgumentException(DataFolder.Error);

            var command = DrawingCommand.Parse(args);
            var (settings, themeName) = DrawingSettings.Load();
            if (command.ListThemes)
            {
                Finish(app, Done, themes: ListThemes(themeName));
                return;
            }
            if (command.Page is var (width, height))
                settings = settings with { PageWidthMm = width, PageHeightMm = height };
            if (command.Theme != null)
                themeName = FindTheme(command.Theme);

            CheckOutputs(command);
            if (command.Edit)
                Edit(app, command, settings, themeName);
            else
                Export(app, command, settings, themeName);
        }
        catch (Exception ex)
        {
            Finish(app, Error, [], ex.Message);
        }
    }

    /// <summary>Full name of the theme the user means.</summary>
    private static string FindTheme(string name)
    {
        var themes = DrawingThemeStore.Load();
        return DrawingThemeStore.Find(themes, name)?.Name
            ?? throw new ArgumentException($"There is no drawing theme named {name}. The themes are: "
                + string.Join(", ", themes.Select(t => NameToUse(themes, t))) + ".");
    }

    private static List<DrawingThemeInfo> ListThemes(string? lastThemeName)
    {
        var themes = DrawingThemeStore.Load();
        var used = DrawingWindow.ResolveThemeByName(themes, lastThemeName) ?? DrawingThemeStore.DefaultTheme(themes);
        return themes.Select(theme => new DrawingThemeInfo(
            NameToUse(themes, theme), DrawingThemeStore.IsBuiltInName(theme.Name), theme == used)).ToList();
    }

    /// <summary>The name as shown in the theme list, or the full name when a user's own theme has the same
    /// name as a built-in one.</summary>
    private static string NameToUse(List<DrawingTheme> themes, DrawingTheme theme)
    {
        var shown = DrawingThemeStore.DisplayName(theme.Name);
        return DrawingThemeStore.Find(themes, shown) == theme ? shown : theme.Name;
    }

    // ---- Export ----

    private static void Export(Application app, DrawingCommand command, DrawingSettings settings, string? themeName)
    {
        var results = new List<DrawingCommandResult>();
        var renderer = DrawingWindow.CreateForExport(new DrawingFileHost(settings, false), themeName);
        try
        {
            foreach (var path in command.Files)
            {
                var result = new DrawingCommandResult { File = path };
                results.Add(result);
                try
                {
                    ExportOne(renderer, path, new DrawingFile(path).Load(), command.Targets, settings, result);
                }
                catch (Exception ex)
                {
                    result.Errors.Add(ex.Message);
                }
            }
        }
        finally
        {
            renderer.Close();
        }
        Finish(app, results.Any(r => r.Errors.Count > 0) ? Error : Done, results);
    }

    private static void ExportOne(DrawingWindow renderer, string path, DrawingWorkspaceDto workspace,
        List<DrawingExportTarget> targets, DrawingSettings settings, DrawingCommandResult result)
    {
        var model = renderer.CaptureForExport(workspace);
        if (model.Bounds.IsEmpty)
            throw new InvalidDataException("The drawing is empty.");

        var region = DrawingExporter.GetRegion(model, settings.PageWidthMm, settings.PageHeightMm);
        foreach (var target in targets)
        {
            foreach (var (output, svg, gray) in Outputs(path, target))
            {
                try
                {
                    var minLinePt = target.Print ? DrawingBookScale.MinLinePt : 0;
                    var widthPx = target.Print
                        ? DrawingExporter.PrintWidthPx(settings.PageWidthMm)
                        : DrawingExporter.EbookWidthPx;
                    var bytes = svg
                        ? new UTF8Encoding(false).GetBytes(DrawingExporter.BuildSvg(
                            model, region, Path.GetFileNameWithoutExtension(path), gray, minLinePt))
                        : DrawingExporter.EncodePng(DrawingExporter.RenderBitmap(model, region, widthPx, gray, minLinePt));
                    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                    DrawingFile.WriteWhole(output, bytes);
                    result.Exported.Add(output);
                }
                catch (Exception ex)
                {
                    result.Errors.Add($"{output}: {ex.Message}");
                }
            }
        }

        result.Warnings.AddRange(DrawingExportPlan
            .DescribeModel(model, region, targets.Any(t => t.Print), targets.Any(t => !t.Print))
            .Where(n => n.Warning)
            .Select(n => string.Join(" ", n.Text.Split('\n').Select(line => line.TrimEnd('.') + "."))));
    }

    private static IEnumerable<(string Path, bool Svg, bool Gray)> Outputs(string drawing, DrawingExportTarget target)
    {
        var start = Path.Combine(target.Folder ?? Path.GetDirectoryName(drawing)!, Path.GetFileNameWithoutExtension(drawing));
        foreach (var gray in new[] { false, true })
        {
            if (!(gray ? target.Gray : target.Color)) continue;
            var path = start + (gray ? "-gray" : "");
            if (target.Svg) yield return (path + ".svg", true, gray);
            if (target.Png) yield return (path + ".png", false, gray);
        }
    }

    /// <summary>Refuses to start when one image would overwrite another.</summary>
    private static void CheckOutputs(DrawingCommand command)
    {
        var twice = command.Files
            .SelectMany(file => command.Targets.SelectMany(target => Outputs(file, target)))
            .GroupBy(output => output.Path, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (twice != null)
            throw new ArgumentException($"Two exports would write the same file: {twice.Key}");
    }

    // ---- Edit ----

    private static void Edit(Application app, DrawingCommand command, DrawingSettings settings, string? themeName)
    {
        var file = new DrawingFile(command.Files[0]);
        if (!Directory.Exists(Path.GetDirectoryName(file.FullPath)))
            throw new DirectoryNotFoundException($"The folder doesn't exist: {Path.GetDirectoryName(file.FullPath)}");

        var result = new DrawingCommandResult { File = file.FullPath };
        _openFile = new Mutex(true, LockName(file.FullPath), out var isFirst);
        if (!isFirst)
        {
            result.Errors.Add("The drawing is already open.");
            Finish(app, AlreadyOpen, [result]);
            return;
        }

        var workspace = file.Exists ? file.Load() : null;
        var host = new DrawingFileHost(settings, command.Page != null)
        {
            File = file,
            Saved = (version, json) =>
            {
                result = new DrawingCommandResult { File = file.FullPath, Version = version };
                if (command.Targets.Count > 0)
                    ExportSaved(command, settings, themeName, json, result);
            },
        };
        var context = new DrawingEditContext
        {
            BaseName = file.BaseName,
            OriginalFileName = file.ListVersions().LastOrDefault() ?? file.VersionName(1),
        };
        var window = new DrawingWindow(host, themeName, workspace, context)
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        if (command.Grayscale is { } grayscale)
            window.SetGrayscale(grayscale);
        window.Closed += (_, _) => Finish(app,
            result.Version == null ? ClosedWithoutSaving : result.Errors.Count > 0 ? Error : Done, [result]);
        window.Show();
        window.Activate();
    }

    private static void ExportSaved(DrawingCommand command, DrawingSettings settings, string? themeName,
        string json, DrawingCommandResult result)
    {
        DrawingWindow? renderer = null;
        try
        {
            renderer = DrawingWindow.CreateForExport(new DrawingFileHost(settings, false), themeName);
            ExportOne(renderer, result.File, DrawingWindow.TryDeserialize(json)!, command.Targets, settings, result);
        }
        catch (Exception ex)
        {
            result.Errors.Add(ex.Message);
        }
        finally
        {
            renderer?.Close();
        }

        if (result.Errors.Count > 0)
        {
            MessageBox.Show("The drawing was saved, but not all images could be exported:\n\n"
                + string.Join("\n", result.Errors), "Export drawing", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string LockName(string path)
        => @"Local\Noted.Drawing." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));

    // ---- Answer ----

    private static void Finish(Application app, int exitCode, List<DrawingCommandResult>? drawings = null,
        string? error = null, List<DrawingThemeInfo>? themes = null)
    {
        var status = exitCode switch
        {
            Done => "done",
            ClosedWithoutSaving => "closed",
            AlreadyOpen => "alreadyOpen",
            _ => "error",
        };
        try
        {
            var json = JsonSerializer.Serialize(new { status, error, drawings, themes }, JsonOptions);
            using var output = Console.OpenStandardOutput();
            output.Write(Encoding.UTF8.GetBytes(json + "\n"));
        }
        catch (IOException)
        {
            // Nobody is listening; the exit code still tells how it went.
        }
        app.Shutdown(exitCode);
    }
}
