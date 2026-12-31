using System.Reflection;

namespace Noted.Services;

/// <summary>Running build version for upgrade checks and persistence (see <c>LastNotedVersion</c>).</summary>
public static class NotedAppVersion
{
    public static string Current { get; } = ReadVersion();

    /// <summary>Branch and short commit hash, or null when built from main (see <c>GitBranch.targets</c>).</summary>
    public static string? Branch { get; } = ReadBranch();

    static string? ReadBranch()
    {
        var metadata = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().ToList();
        var branch = metadata.FirstOrDefault(m => m.Key == "GitBranch")?.Value;
        if (string.IsNullOrEmpty(branch))
            return null;

        var commit = metadata.FirstOrDefault(m => m.Key == "GitCommit")?.Value;
        return string.IsNullOrEmpty(commit) ? branch : $"{branch} {commit}";
    }

    static string ReadVersion()
    {
        var asm = Assembly.GetExecutingAssembly();
        var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            // Informational often includes "+hash"; keep semver-ish prefix for folders/logs.
            var plus = info.IndexOf('+', StringComparison.Ordinal);
            return plus >= 0 ? info[..plus].Trim() : info.Trim();
        }

        return asm.GetName().Version?.ToString(3) ?? "0.0.0";
    }
}
