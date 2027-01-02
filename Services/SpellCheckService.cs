using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Noted.Services;

/// <summary>English spellchecking with the spellchecker in Windows. It works offline.</summary>
public sealed class SpellCheckService
{
    public const int MaxSuggestions = 5;

    /// <summary>A word is right when any of these accepts it, so that both "color" and "colour" are.</summary>
    private static readonly string[] Languages = ["en-US", "en-GB"];

    private readonly List<ISpellChecker> _checkers;
    private readonly Dictionary<string, bool> _results = new(StringComparer.Ordinal);

    private SpellCheckService(List<ISpellChecker> checkers) => _checkers = checkers;

    /// <summary>Null when English spellchecking isn't installed in Windows.</summary>
    public static SpellCheckService? TryCreate()
    {
        try
        {
            var factory = (ISpellCheckerFactory)new SpellCheckerFactory();
            var checkers = Languages.Where(factory.IsSupported).Select(factory.CreateSpellChecker).ToList();
            return checkers.Count > 0 ? new SpellCheckService(checkers) : null;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <param name="ranges">The selected parts of the text, or null for all of it.</param>
    /// <param name="isKnown">Words that are right although Windows doesn't know them.</param>
    public List<SpellWord> FindMistakes(string text, IReadOnlyList<(int Start, int End)>? ranges, Func<string, bool> isKnown)
    {
        if (ranges != null)
            ranges = ranges.Select(range => SpellCheckText.ExpandToWholeWords(text, range.Start, range.End)).ToList();

        // A word selected on its own is checked even if it is one that is normally skipped.
        if (ranges is [var (start, end)] && SpellCheckText.FindSingleWord(text, start, end) is { } single)
            return CheckWord(single, isKnown, skipTechnical: false).ToList();

        return SpellCheckText.FindWords(text)
            .Where(word => ranges == null || ranges.Any(range => word.Start >= range.Start && word.End <= range.End))
            .SelectMany(word => CheckWord(word, isKnown, skipTechnical: true))
            .ToList();
    }

    /// <summary>The misspelled word at this place in the text, or null when it is right or isn't a word to check.</summary>
    public SpellWord? FindMistakeAt(string text, int offset, Func<string, bool> isKnown)
    {
        bool IsHere(SpellWord word) => word.Start <= offset && offset <= word.End;
        return SpellCheckText.FindWords(text)
            .Where(IsHere)
            .SelectMany(word => CheckWord(word, isKnown, skipTechnical: true))
            .Where(IsHere)
            .Select(word => (SpellWord?)word)
            .FirstOrDefault();
    }

    /// <summary>The best suggestions from each language in turn.</summary>
    public List<string> Suggest(string word)
    {
        var allCaps = SpellCheckText.IsAllCaps(word);
        var query = Normalize(allCaps ? word.ToLowerInvariant() : word);
        var perLanguage = _checkers.Select(checker => ReadAll(checker.Suggest(query))).ToList();
        return Enumerable.Range(0, MaxSuggestions)
            .SelectMany(i => perLanguage.Where(list => i < list.Count).Select(list => list[i]))
            .Select(suggestion => allCaps ? suggestion.ToUpperInvariant() : suggestion)
            .Where(suggestion => suggestion != word)
            .Distinct()
            .Take(MaxSuggestions)
            .ToList();
    }

    private IEnumerable<SpellWord> CheckWord(SpellWord word, Func<string, bool> isKnown, bool skipTechnical)
    {
        bool IsRight(string text)
            => (skipTechnical && SpellCheckText.IsTechnicalWord(text))
                || isKnown(Normalize(text))
                || isKnown(Normalize(SpellCheckText.WithoutPossessive(text)))
                || IsCorrect(text);

        if (IsRight(word.Text))
            return [];
        return word.Text.Contains('-')
            ? SpellCheckText.SplitAtHyphens(word).Where(part => !IsRight(part.Text))
            : [word];
    }

    private bool IsCorrect(string word)
    {
        word = Normalize(word);
        if (_results.TryGetValue(word, out var correct))
            return correct;

        // Windows accepts anything in capitals, so those are checked as MONDAY -> monday or Monday.
        var lower = word.ToLowerInvariant();
        correct = SpellCheckText.IsAllCaps(word)
            ? IsAccepted(lower) || IsAccepted(char.ToUpperInvariant(lower[0]) + lower[1..])
            : IsAccepted(word);
        return _results[word] = correct;
    }

    private bool IsAccepted(string word)
        => _checkers.Any(checker => checker.Check(word).Next(out _) != 0);

    /// <summary>Typographic apostrophes are the same as straight ones.</summary>
    private static string Normalize(string word) => word.Replace('’', '\'');

    private static List<string> ReadAll(IEnumString strings)
    {
        var result = new List<string>();
        var next = new string[1];
        while (strings.Next(1, next, IntPtr.Zero) == 0)
            result.Add(next[0]);
        return result;
    }

    [ComImport, Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC")]
    private class SpellCheckerFactory;

    [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellCheckerFactory
    {
        IEnumString GetSupportedLanguages();
        [return: MarshalAs(UnmanagedType.Bool)]
        bool IsSupported([MarshalAs(UnmanagedType.LPWStr)] string languageTag);
        ISpellChecker CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string languageTag);
    }

    /// <summary>Only the first methods, in the order Windows has them.</summary>
    [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellChecker
    {
        [return: MarshalAs(UnmanagedType.LPWStr)]
        string GetLanguageTag();
        IEnumSpellingError Check([MarshalAs(UnmanagedType.LPWStr)] string text);
        IEnumString Suggest([MarshalAs(UnmanagedType.LPWStr)] string word);
    }

    [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumSpellingError
    {
        /// <summary>0 when there is an error, 1 when there are no more.</summary>
        [PreserveSig]
        int Next([MarshalAs(UnmanagedType.IUnknown)] out object? error);
    }
}
