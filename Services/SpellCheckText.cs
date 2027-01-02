using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Noted.Services;

public readonly record struct SpellWord(int Start, int Length, string Text)
{
    public int End => Start + Length;
}

/// <summary>Finds the words to spellcheck in a text, and leaves out what isn't prose: links, paths, code, JSON, tags and so on.</summary>
public static class SpellCheckText
{
    /// <summary>A run without spaces that is longer than this is data, not words.</summary>
    private const int MaxTokenLength = 60;
    private const int MaxJsonLength = 500_000;

    private static readonly Regex WordRegex = new(
        @"[\p{L}\p{M}\p{N}_]+(?:['’\-][\p{L}\p{M}\p{N}_]+)*", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex TokenRegex = new(@"\S+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex InlineCodeRegex = new(@"`[^`\r\n]+`", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex TagRegex = new(
        @"(?<![\p{L}\p{N}_])#[\p{L}\p{N}]+(?:-[\p{L}\p{N}]+)*", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex JsonPropertyRegex = new(
        @"^[ \t]*""[^""\r\n]*""[ \t]*:", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex FileNameRegex = new(
        @"^[\p{L}\p{N}_-]+(?:\.[\p{L}\p{N}_-]+)*\.[a-z][a-z0-9]{0,9}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly char[] TokenPunctuation = ['.', ',', ';', ':', '!', '?', '(', ')', '[', ']', '"', '\'', '<', '>', '*'];

    /// <summary>Words outside everything that should be skipped. Hyphenated words come as one.</summary>
    public static List<SpellWord> FindWords(string text)
    {
        var skipped = new bool[text.Length];
        SkipLinesAndBlocks(text, skipped);
        foreach (Match match in InlineCodeRegex.Matches(text))
            Skip(skipped, match.Index, match.Index + match.Length);
        foreach (Match match in TagRegex.Matches(text))
            Skip(skipped, match.Index, match.Index + match.Length);
        foreach (Match match in TokenRegex.Matches(text))
        {
            if (!skipped[match.Index] && IsTechnicalToken(match.Value))
                Skip(skipped, match.Index, match.Index + match.Length);
        }

        return WordRegex.Matches(text)
            .Where(match => !skipped[match.Index] && !skipped[match.Index + match.Length - 1])
            .Select(match => new SpellWord(match.Index, match.Length, match.Value))
            .ToList();
    }

    /// <summary>Grows a selection so that no word is cut off.</summary>
    public static (int Start, int End) ExpandToWholeWords(string text, int start, int end)
    {
        if (start >= end)
            return (start, end);
        while (IsInsideWord(text, start))
            start--;
        while (IsInsideWord(text, end))
            end++;
        return (start, end);
    }

    /// <summary>The word, when there is exactly one in the range and it isn't part of an image marker or a ``` line.</summary>
    public static SpellWord? FindSingleWord(string text, int start, int end)
    {
        var matches = WordRegex.Matches(text[start..end]);
        if (matches.Count != 1)
            return null;

        var lineStart = start + matches[0].Index;
        while (lineStart > 0 && text[lineStart - 1] is not ('\n' or '\r'))
            lineStart--;
        var line = text.AsSpan(lineStart).TrimStart(" \t");
        if (IsFence(line) || line.StartsWith("^<"))
            return null;
        return new SpellWord(start + matches[0].Index, matches[0].Length, matches[0].Value);
    }

    /// <summary>The words between the hyphens, or the word itself.</summary>
    public static IEnumerable<SpellWord> SplitAtHyphens(SpellWord word)
    {
        var start = 0;
        foreach (var part in word.Text.Split('-'))
        {
            yield return new SpellWord(word.Start + start, part.Length, part);
            start += part.Length + 1;
        }
    }

    /// <summary>Words that are names of things rather than prose: x2, max_count, camelCase, HTTP.</summary>
    public static bool IsTechnicalWord(string word)
    {
        if (word.Length < 2 || IsAllCaps(word))
            return true;
        for (var i = 0; i < word.Length; i++)
        {
            var c = word[i];
            if (c == '_' || char.IsNumber(c))
                return true;
            if (i > 0 && char.IsUpper(c) && char.IsLower(word[i - 1]))
                return true;
            // Other alphabets than Latin.
            if (c > '\u024F' && char.IsLetter(c))
                return true;
        }
        return false;
    }

    /// <summary>Also true for the plural or possessive of an abbreviation, like PDF's.</summary>
    public static bool IsAllCaps(string word)
    {
        word = WithoutPossessive(word);
        return word.Any(char.IsUpper) && !word.Any(char.IsLower);
    }

    public static string WithoutPossessive(string word)
        => word.Length > 2 && word[^1] == 's' && word[^2] is '\'' or '’' ? word[..^2] : word;

    public static bool IsWordChar(char c)
        => c == '_' || char.IsLetterOrDigit(c)
            || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.NonSpacingMark
                or System.Globalization.UnicodeCategory.SpacingCombiningMark;

    /// <summary>Whether a word goes on across this offset.</summary>
    public static bool IsInsideWord(string text, int offset)
    {
        if (offset <= 0 || offset >= text.Length)
            return false;
        var before = text[offset - 1];
        var after = text[offset];
        if (IsWordChar(before))
            return IsWordChar(after) || (IsJoiner(after) && offset + 1 < text.Length && IsWordChar(text[offset + 1]));
        return IsJoiner(before) && IsWordChar(after) && offset >= 2 && IsWordChar(text[offset - 2]);
    }

    private static bool IsJoiner(char c) => c is '\'' or '’' or '-';

    private static bool IsFence(ReadOnlySpan<char> trimmedLine) => trimmedLine.StartsWith("```");

    private static void Skip(bool[] skipped, int start, int end) => Array.Fill(skipped, true, start, end - start);

    private static void SkipLinesAndBlocks(string text, bool[] skipped)
    {
        int? openFence = null;
        var jsonEnd = 0;
        for (var start = 0; start < text.Length;)
        {
            var end = text.IndexOf('\n', start);
            end = end < 0 ? text.Length : end + 1;
            var line = text.AsSpan(start, end - start).Trim();
            if (IsFence(line))
            {
                // The line itself is never prose. What is between is only code when there is a closing line.
                Skip(skipped, start, end);
                if (openFence is { } open)
                    Skip(skipped, open, end);
                openFence = openFence == null ? start : null;
            }
            else if (line.StartsWith("^<") && line.EndsWith(">"))
            {
                Skip(skipped, start, end);
            }
            else if (start >= jsonEnd && line.Length > 0)
            {
                var contentStart = start + text.AsSpan(start, end - start).IndexOfAnyExcept(" \t");
                if (line[0] is '{' or '[' && TryFindJsonEnd(text, contentStart, out jsonEnd))
                    Skip(skipped, contentStart, jsonEnd);
                else if (line[0] == '"' && JsonPropertyRegex.IsMatch(text[start..end]))
                    Skip(skipped, start, end);
            }
            start = end;
        }
    }

    private static bool TryFindJsonEnd(string text, int start, out int end)
    {
        end = 0;
        var first = start + 1;
        while (first < text.Length && char.IsWhiteSpace(text[first]))
            first++;
        if (first >= text.Length || (text[start] == '{' ? text[first] is not ('"' or '}') : !"]{[\"-0123456789tfn".Contains(text[first])))
            return false;

        var depth = 0;
        var inString = false;
        var limit = Math.Min(text.Length, start + MaxJsonLength);
        for (var i = start; i < limit; i++)
        {
            var c = text[i];
            if (inString)
            {
                if (c == '\\')
                    i++;
                else if (c == '"')
                    inString = false;
                else if (c == '\n')
                    return false;
            }
            else if (c == '"')
            {
                inString = true;
            }
            else if (c is '{' or '[')
            {
                depth++;
            }
            else if (c is '}' or ']' && --depth == 0)
            {
                end = i + 1;
                break;
            }
        }
        if (end == 0)
            return false;

        try
        {
            using var _ = JsonDocument.Parse(text.AsMemory(start, end - start),
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Links, e-mail addresses, file paths, file names and bits of code.</summary>
    private static bool IsTechnicalToken(string token)
    {
        if (token.Length > MaxTokenLength
            || token.Contains('\\') || token.Contains('@') || token.Contains('=')
            || token.Contains("://") || token.Contains("::") || token.Contains("()"))
            return true;

        var trimmed = token.Trim(TokenPunctuation);
        if (trimmed.StartsWith("www.", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("--")
            || trimmed.StartsWith('/') || trimmed.StartsWith("~/") || token.StartsWith("./") || token.StartsWith("../"))
            return true;
        return trimmed.Count(c => c == '/') >= 2
            || FileNameRegex.IsMatch(trimmed[(trimmed.LastIndexOf('/') + 1)..]);
    }
}
