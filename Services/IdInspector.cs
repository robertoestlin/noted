using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Noted.Services;

public enum IdPartRole { Time, Random, Version, Counter, Machine, Process, Hash, Plain }

/// <summary>What a part of an ID means. One part can be split over several places in the text.</summary>
public sealed record IdPart(string Name, IdPartRole Role, int Bits, string Value);

/// <summary>A piece of the text. <see cref="Part"/> is null for dashes.</summary>
public sealed record IdSegment(string Text, IdPart? Part, string Binary = "");

/// <summary>One way to read an ID. <see cref="Layout"/> is the text in pieces, or the bits when
/// the text can't be split.</summary>
public sealed record IdReading(string Title, IdValue Id, IReadOnlyList<IdSegment> Layout, IReadOnlyList<IdPart> Parts)
{
    public DateTimeOffset? Created { get; init; }
    public string Note { get; init; } = "";
    /// <summary>The layout shows bits and not the text itself.</summary>
    public bool LayoutIsBinary { get; init; }
}

/// <summary>Explains the parts of an ID, and works out what kind of ID a pasted text is.</summary>
public static partial class IdInspector
{
    private const string NoMeaning = "No meaning of its own";

    /// <summary>Explains an ID of a known kind.</summary>
    public static IdReading Explain(IdKind kind, IdValue id, DateTimeOffset? snowflakeEpoch = null) => kind switch
    {
        IdKind.ObjectId => ObjectIdNew(id),
        IdKind.ObjectIdLegacy => ObjectIdOld(id),
        IdKind.Ulid => Ulid(id),
        IdKind.NanoId => NanoId(id),
        IdKind.Snowflake => Snowflake(id, snowflakeEpoch ?? IdGenerator.TwitterEpoch, "Snowflake"),
        IdKind.SqlSequential => SqlSequential(id),
        _ => Uuid(id)
    };

    /// <summary>All likely ways to read the text, the most likely first. Empty when it isn't a known ID.</summary>
    public static IReadOnlyList<IdReading> Inspect(string? input)
    {
        var text = Unwrap(input ?? "");
        if (text.Length == 0)
            return [];

        if (Guid.TryParseExact(text, "D", out var guid) || Guid.TryParseExact(text, "N", out guid))
            return UuidReadings(guid.ToByteArray(bigEndian: true));

        if (text.Length == 24 && text.All(char.IsAsciiHexDigit))
        {
            var id = new IdValue(IdFamily.ObjectId, text.ToLowerInvariant(), Convert.FromHexString(text));
            return [ObjectIdNew(id), ObjectIdOld(id)];
        }

        if (TryParseUlid(text, out var ulid))
            return [Ulid(ulid)];

        if (text.Length is >= 15 and <= 19 && text.All(char.IsAsciiDigit)
            && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            var id = IdGenerator.Snowflake(number);
            IdReading[] readings =
            [
                Snowflake(id, IdGenerator.TwitterEpoch, "Snowflake from X (Twitter)"),
                Snowflake(id, IdGenerator.DiscordEpoch, "Snowflake from Discord")
            ];
            // A time in the future means the wrong start date.
            var likely = readings.Where(r => r.Created <= DateTimeOffset.UtcNow.AddDays(1)).ToArray();
            return likely.Length > 0 ? likely : readings;
        }

        if (TryParseBase64(text, out var bytes))
        {
            var standard = Uuid(IdGenerator.Uuid(bytes));
            var dotNet = Uuid(IdGenerator.Uuid(SwapDotNetOrder(bytes)));
            standard = standard with { Title = standard.Title + ", from Base64 in standard byte order" };
            dotNet = dotNet with { Title = dotNet.Title + ", from Base64 in .NET byte order" };
            return IsStandard(dotNet.Id.Bytes) && !IsStandard(standard.Id.Bytes) ? [dotNet, standard] : [standard, dotNet];
        }

        return text.Length is >= 8 and <= 64 && text.All(IdGenerator.UrlAlphabet.Contains)
            ? [NanoId(new IdValue(IdFamily.NanoId, text, [])) with
                {
                    Title = "Possibly a NanoID",
                    Note = "It uses the same characters as a NanoID, but nothing in the text can prove it."
                }]
            : [];
    }

    /// <summary>Between standard byte order and the order of .NET's <c>Guid.ToByteArray()</c>.</summary>
    public static byte[] SwapDotNetOrder(byte[] bytes) => new Guid(bytes).ToByteArray(bigEndian: true);

    // ---- UUID ----

    private static List<IdReading> UuidReadings(byte[] bytes)
    {
        var id = IdGenerator.Uuid(bytes);
        var readings = new List<IdReading> { Uuid(id) };

        if (IsStandard(bytes) && bytes[6] >> 4 == 8 && IsPlausible(SqlSequential(id).Created))
            readings.Add(SqlSequential(id) with { Title = "Possibly SQL Server sequential, as made here" });

        // NEWSEQUENTIALID() makes version 1, with the bytes of the first three groups reversed.
        var swapped = SwapDotNetOrder(bytes);
        if (IsStandard(swapped) && swapped[6] >> 4 == 1 && bytes[6] >> 4 != 1)
        {
            var original = Uuid(IdGenerator.Uuid(swapped));
            if (IsPlausible(original.Created))
                readings.Add(original with
                {
                    Title = "Possibly from SQL Server's NEWSEQUENTIALID()",
                    Note = "Shown with the bytes of the first three groups put back in version 1 order."
                });
        }
        return readings;
    }

    private static bool IsPlausible(DateTimeOffset? time)
        => time is { } t && t.Year >= 1995 && t <= DateTimeOffset.UtcNow.AddYears(10);

    /// <summary>The variant bits are 10, and the version is one that exists.</summary>
    private static bool IsStandard(byte[] bytes) => bytes[8] >> 6 == 2 && bytes[6] >> 4 is >= 1 and <= 8;

    private static IdReading Uuid(IdValue id)
    {
        var b = id.Bytes;
        if (b.All(x => x == 0))
            return Whole(id, "Nil UUID", "All zeros", "Means \"no ID\".");
        if (b.All(x => x == 0xFF))
            return Whole(id, "Max UUID", "All ones", "Used as an end marker, after every other UUID.");
        if (!IsStandard(b))
            return Whole(id, "Not a standard UUID", "Unknown content",
                "The version or variant isn't one from the standard. It may be made by hand, or have its bytes in another order.");

        var version = b[6] >> 4;
        var versionPart = new IdPart("Version", IdPartRole.Version, 4, version.ToString(CultureInfo.InvariantCulture));
        var variantPart = new IdPart("Variant", IdPartRole.Version, 2,
            $"The digit {b[8] >> 4:x} is {b[8] >> 4:b4} in binary. It starts with 10 in every standard UUID except Nil and Max.");

        switch (version)
        {
            case 1:
            case 6:
            {
                var ticks = GregorianTicks(b, version == 6);
                var created = IdGenerator.GregorianEpoch.AddTicks(ticks);
                var time = new IdPart("Time", IdPartRole.Time, 60, FormatTime(created, "yyyy-MM-dd HH:mm:ss.fffffff")
                    + (version == 1 ? ". The lowest digits come first, so it doesn't sort by time." : ""));
                var clock = new IdPart("Clock sequence", IdPartRole.Counter, 14,
                    $"{BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(8)) & 0x3FFF}. Keeps IDs apart if the clock is set back.");
                var node = new IdPart("Node", IdPartRole.Machine, 48, (b[10] & 1) == 1
                    ? "Random, not a real network card"
                    : $"{string.Join(':', b[10..].Select(x => x.ToString("X2")))}, probably the address of a network card");
                return Hex(id, $"UUID version {version}", [time, versionPart, variantPart, clock, node],
                    i => i < 12 ? time : i == 12 ? versionPart : i < 16 ? time : i == 16 ? variantPart : i < 20 ? clock : node)
                    with { Created = created };
            }

            case 2:
            {
                var local = new IdPart("Local ID", IdPartRole.Process, 32,
                    $"{BinaryPrimitives.ReadUInt32BigEndian(b)}. A user or group number.");
                var ticks = GregorianTicks(b, false) & ~0xFFFFFFFFL;
                var created = IdGenerator.GregorianEpoch.AddTicks(ticks);
                var time = new IdPart("Time", IdPartRole.Time, 28, FormatTime(created, "yyyy-MM-dd HH:mm") + ", or up to 7 minutes later");
                var clock = new IdPart("Clock sequence", IdPartRole.Counter, 6, (b[8] & 0x3F).ToString(CultureInfo.InvariantCulture));
                var domain = new IdPart("Domain", IdPartRole.Process, 8,
                    b[9] switch { 0 => "0, a user", 1 => "1, a group", 2 => "2, an organization", var d => d.ToString(CultureInfo.InvariantCulture) });
                var node = new IdPart("Node", IdPartRole.Machine, 48, string.Join(':', b[10..].Select(x => x.ToString("X2"))));
                return Hex(id, "UUID version 2", [local, time, versionPart, variantPart, clock, domain, node],
                    i => i < 8 ? local : i < 12 ? time : i == 12 ? versionPart : i < 16 ? time : i == 16 ? variantPart
                        : i == 17 ? clock : i < 20 ? domain : node) with { Created = created };
            }

            case 3:
            case 5:
            {
                var hash = new IdPart("Hash", IdPartRole.Hash, 122,
                    $"{(version == 5 ? "SHA-1" : "MD5")} of the namespace and the name. They can't be read back from it, but a guess can be checked.");
                return Hex(id, $"UUID version {version}", [hash, versionPart, variantPart],
                    i => i == 12 ? versionPart : i == 16 ? variantPart : hash);
            }

            case 7:
            {
                var created = TryFromMilliseconds(ReadUInt48(b));
                var time = new IdPart("Time", IdPartRole.Time, 48, FormatMilliseconds(ReadUInt48(b)));
                var order = new IdPart("Random or counter", IdPartRole.Counter, 12,
                    $"{BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(6)) & 0xFFF}. Can keep the order within one millisecond.");
                var random = new IdPart("Random", IdPartRole.Random, 62, NoMeaning);
                return Hex(id, "UUID version 7", [time, versionPart, order, variantPart, random],
                    i => i < 12 ? time : i == 12 ? versionPart : i < 16 ? order : i == 16 ? variantPart : random)
                    with { Created = created };
            }

            case 8:
            {
                var custom = new IdPart("Own content", IdPartRole.Hash, 122, "Only the program that made it knows what it means.");
                return Hex(id, "UUID version 8", [custom, versionPart, variantPart],
                    i => i == 12 ? versionPart : i == 16 ? variantPart : custom);
            }

            default:
            {
                var random = new IdPart("Random", IdPartRole.Random, 122, NoMeaning);
                return Hex(id, "UUID version 4", [random, versionPart, variantPart],
                    i => i == 12 ? versionPart : i == 16 ? variantPart : random);
            }
        }
    }

    private static IdReading SqlSequential(IdValue id)
    {
        var b = id.Bytes;
        var ms = ReadUInt48(b.AsSpan(10));
        var created = TryFromMilliseconds(ms);
        var random = new IdPart("Random", IdPartRole.Random, 60, NoMeaning);
        var version = new IdPart("Version", IdPartRole.Version, 4, "8, since this layout isn't in the standard");
        var variant = new IdPart("Variant", IdPartRole.Version, 2, "10 in binary, as in every standard UUID");
        var counter = new IdPart("Counter", IdPartRole.Counter, 14,
            $"{BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(8)) & 0x3FFF}. Keeps the order within one millisecond. SQL Server compares it second.");
        var time = new IdPart("Time", IdPartRole.Time, 48,
            (created is { } c ? FormatTime(c) : "Outside the calendar") + ". SQL Server compares it first.");
        return Hex(id, "SQL Server sequential", [random, version, variant, counter, time],
            i => i == 12 ? version : i < 16 ? random : i == 16 ? variant : i < 20 ? counter : time) with { Created = created };
    }

    private static IdReading Whole(IdValue id, string title, string name, string value)
    {
        var part = new IdPart(name, IdPartRole.Plain, 128, value);
        return Hex(id, title, [part], _ => part);
    }

    private static long GregorianTicks(byte[] b, bool sortable)
    {
        long first = BinaryPrimitives.ReadUInt32BigEndian(b);
        long middle = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(4));
        long last = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(6)) & 0xFFF;
        return sortable ? first << 28 | middle << 12 | last : last << 48 | middle << 32 | first;
    }

    // ---- ObjectId ----

    private static (IdPart Time, IdPart Counter, DateTimeOffset Created) ObjectIdEnds(byte[] b)
    {
        var seconds = BinaryPrimitives.ReadUInt32BigEndian(b);
        var created = DateTimeOffset.FromUnixTimeSeconds(seconds);
        return (new IdPart("Time", IdPartRole.Time, 32, $"{FormatTime(created, "yyyy-MM-dd HH:mm:ss")} ({seconds} s since 1970)"),
            new IdPart("Counter", IdPartRole.Counter, 24,
                $"{b[9] << 16 | b[10] << 8 | b[11]}. Goes up by one for each ID, from a random start."),
            created);
    }

    private static IdReading ObjectIdNew(IdValue id)
    {
        var (time, counter, created) = ObjectIdEnds(id.Bytes);
        var random = new IdPart("Random value", IdPartRole.Random, 40, "Chosen once each time a program starts");
        return Hex(id, "MongoDB ObjectId, new layout", [time, random, counter], i => i < 8 ? time : i < 18 ? random : counter)
            with { Created = created, Note = ObjectIdNote };
    }

    private static IdReading ObjectIdOld(IdValue id)
    {
        var (time, counter, created) = ObjectIdEnds(id.Bytes);
        var machine = new IdPart("Machine", IdPartRole.Machine, 24,
            $"{Convert.ToHexStringLower(id.Bytes, 4, 3)}. Stands for the computer: a hash of its name or network cards, or a random number, depending on the driver.");
        var process = new IdPart("Process", IdPartRole.Process, 16,
            $"{BinaryPrimitives.ReadUInt16BigEndian(id.Bytes.AsSpan(7))}, the process ID. Some drivers wrote its bytes the other way around.");
        return Hex(id, "MongoDB ObjectId, old layout", [time, machine, process, counter],
            i => i < 8 ? time : i < 14 ? machine : i < 18 ? process : counter)
            with { Created = created, Note = ObjectIdNote };
    }

    private const string ObjectIdNote =
        "The text doesn't show which layout was used. Time and counter are the same in both, only the middle differs.";

    // ---- Others ----

    private static IdReading Ulid(IdValue id)
    {
        var ms = ReadUInt48(id.Bytes);
        var created = TryFromMilliseconds(ms);
        var time = new IdPart("Time", IdPartRole.Time, 48, FormatMilliseconds(ms));
        var random = new IdPart("Random", IdPartRole.Random, 80, "Counted up by one when several are made in the same millisecond");
        return new IdReading("ULID", id,
            [
                new IdSegment(id.Text[..10], time, Bits(id.Text[..10])),
                new IdSegment(id.Text[10..], random, Bits(id.Text[10..]))
            ], [time, random]) { Created = created };

        static string Bits(string text)
            => string.Join(' ', text.Select(c => IdGenerator.Crockford.IndexOf(c).ToString("b5", CultureInfo.InvariantCulture)));
    }

    private static IdReading NanoId(IdValue id)
    {
        var random = new IdPart("Random", IdPartRole.Random, 0, $"{id.Text.Length} random characters, and nothing else");
        return new IdReading("NanoID", id, [new IdSegment(id.Text, random)], [random]);
    }

    private static IdReading Snowflake(IdValue id, DateTimeOffset epoch, string title)
    {
        var value = BinaryPrimitives.ReadInt64BigEndian(id.Bytes);
        var created = epoch.AddMilliseconds(value >> 22);
        var sign = new IdPart("Sign", IdPartRole.Version, 1, "Always 0, so the number is never negative");
        var time = new IdPart("Time", IdPartRole.Time, 41,
            $"{FormatTime(created)} ({value >> 22} ms since {epoch.UtcDateTime:yyyy-MM-dd})");
        var machine = new IdPart("Machine", IdPartRole.Machine, 10, $"{value >> 12 & 1023}");
        var sequence = new IdPart("Sequence", IdPartRole.Counter, 12, $"{value & 4095}. Starts at 0 in each millisecond.");
        var bits = value.ToString("b64", CultureInfo.InvariantCulture);
        return new IdReading(title, id,
            [
                new IdSegment(bits[..1], sign), new IdSegment(bits[1..42], time),
                new IdSegment(bits[42..52], machine), new IdSegment(bits[52..], sequence)
            ], [sign, time, machine, sequence])
        {
            Created = created,
            LayoutIsBinary = true,
            Note = "The number can't be split by its digits, so its 64 bits are shown. The time is only right with the right start date."
        };
    }

    // ---- Helpers ----

    /// <summary>Splits hex text into pieces. <paramref name="partAt"/> gets the number of the hex digit, without dashes.</summary>
    private static IdReading Hex(IdValue id, string title, IReadOnlyList<IdPart> parts, Func<int, IdPart> partAt)
    {
        var segments = new List<IdSegment>();
        var digit = 0;
        foreach (var c in id.Text)
        {
            var part = c == '-' ? null : partAt(digit++);
            if (segments.Count > 0 && ReferenceEquals(segments[^1].Part, part))
                segments[^1] = segments[^1] with { Text = segments[^1].Text + c };
            else
                segments.Add(new IdSegment(c.ToString(), part));
        }
        return new IdReading(title, id, segments.Select(s => s.Part == null ? s : s with { Binary = HexBits(s.Text) }).ToList(), parts);
    }

    private static string HexBits(string hex)
        => string.Join(' ', hex.Select(c => Convert.ToInt32(c.ToString(), 16).ToString("b4", CultureInfo.InvariantCulture)));

    private static long ReadUInt48(ReadOnlySpan<byte> bytes)
        => (long)BinaryPrimitives.ReadUInt16BigEndian(bytes) << 32 | BinaryPrimitives.ReadUInt32BigEndian(bytes[2..]);

    private static DateTimeOffset? TryFromMilliseconds(long ms)
        => ms <= DateTimeOffset.MaxValue.ToUnixTimeMilliseconds() ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;

    private static string FormatMilliseconds(long ms) => TryFromMilliseconds(ms) is { } time
        ? $"{FormatTime(time)} ({ms} ms since 1970)"
        : $"{ms} ms since 1970, which is outside the calendar";

    public static string FormatTime(DateTimeOffset time, string format = "yyyy-MM-dd HH:mm:ss.fff")
        => time.UtcDateTime.ToString(format, CultureInfo.InvariantCulture) + " UTC";

    private static bool TryParseUlid(string text, out IdValue id)
    {
        id = null!;
        if (text.Length != 26)
            return false;
        // As the alphabet says: I and L are read as 1, and O as 0.
        text = text.ToUpperInvariant().Replace('I', '1').Replace('L', '1').Replace('O', '0');
        if (text[0] > '7' || !text.All(IdGenerator.Crockford.Contains))
            return false;
        var value = UInt128.Zero;
        foreach (var c in text)
            value = value << 5 | (UInt128)(uint)IdGenerator.Crockford.IndexOf(c);
        var bytes = new byte[16];
        BinaryPrimitives.WriteUInt128BigEndian(bytes, value);
        id = new IdValue(IdFamily.Ulid, text, bytes);
        return true;
    }

    /// <summary>16 bytes as Base64, which is 22 characters and maybe ==.</summary>
    private static bool TryParseBase64(string text, out byte[] bytes)
    {
        bytes = [];
        var body = text.EndsWith("==", StringComparison.Ordinal) ? text[..^2] : text;
        // The last character only holds 2 bits, which leaves four possible ones.
        if (body.Length != 22 || !"AQgw".Contains(body[^1]))
            return false;
        bytes = new byte[16];
        return Convert.TryFromBase64String(body.Replace('-', '+').Replace('_', '/') + "==", bytes, out var written) && written == 16;
    }

    /// <summary>Takes the ID out of text like <c>ObjectId("...")</c>, <c>new Guid("...")</c>, <c>{...}</c> and <c>urn:uuid:...</c>.</summary>
    private static string Unwrap(string text)
    {
        text = text.Trim().TrimEnd(',', ';').Trim();
        if (WrapperPattern().Match(text) is { Success: true } match)
            text = match.Groups[1].Value;
        text = text.Trim().Trim('"', '\'', '{', '}', '(', ')').Trim();
        return text.StartsWith("urn:uuid:", StringComparison.OrdinalIgnoreCase) ? text[9..] : text;
    }

    [GeneratedRegex("""^[\w.\s]+\(\s*["']([^"']+)["']\s*\)$""")]
    private static partial Regex WrapperPattern();
}
