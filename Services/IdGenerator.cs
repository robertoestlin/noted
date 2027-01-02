using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Noted.Services;

public enum IdKind
{
    UuidV4, UuidV7, UuidV5, UuidV3, UuidV1, UuidV6, UuidV2, UuidV8, UuidNil, UuidMax, SqlSequential,
    ObjectId, ObjectIdLegacy, Ulid, NanoId, Snowflake
}

public enum IdFamily { Uuid, ObjectId, Ulid, NanoId, Snowflake }

/// <summary>An ID as text in its usual form, and as bytes in the order they are written.
/// A NanoID is only text.</summary>
public sealed record IdValue(IdFamily Family, string Text, byte[] Bytes);

/// <summary>The message is shown to the user.</summary>
public sealed class IdOptionException(string message) : Exception(message);

/// <summary>What to generate. Kinds ignore the options they don't use.</summary>
public sealed class IdRequest
{
    public IdKind Kind { get; init; }
    public int Count { get; init; } = 1;
    /// <summary>Empty means now.</summary>
    public DateTimeOffset? Time { get; init; }
    public Guid Namespace { get; init; } = IdGenerator.DnsNamespace;
    /// <summary>For v3 and v5, which make one ID for each name.</summary>
    public IReadOnlyList<string> Names { get; init; } = [];
    /// <summary>For v8. Empty means random.</summary>
    public string CustomHex { get; init; } = "";
    public string MachineName { get; init; } = "";
    public int ProcessId { get; init; }
    public int NanoLength { get; init; } = 21;
    public string NanoAlphabet { get; init; } = IdGenerator.UrlAlphabet;
    public int SnowflakeMachine { get; init; }
    public DateTimeOffset SnowflakeEpoch { get; init; } = IdGenerator.TwitterEpoch;
}

/// <summary>Makes the IDs in the GUID Generator. IDs made in one go sort in the order they were made,
/// for the kinds that sort by time.</summary>
public static class IdGenerator
{
    public const int MaxCount = 10_000;
    public const int MaxNanoLength = 128;
    public const string UrlAlphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz-";
    public const string Crockford = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    public static readonly Guid DnsNamespace = new("6ba7b810-9dad-11d1-80b4-00c04fd430c8");
    public static readonly Guid UrlNamespace = new("6ba7b811-9dad-11d1-80b4-00c04fd430c8");
    public static readonly Guid OidNamespace = new("6ba7b812-9dad-11d1-80b4-00c04fd430c8");
    public static readonly Guid X500Namespace = new("6ba7b814-9dad-11d1-80b4-00c04fd430c8");

    public static readonly DateTimeOffset TwitterEpoch = DateTimeOffset.FromUnixTimeMilliseconds(1288834974657);
    public static readonly DateTimeOffset DiscordEpoch = DateTimeOffset.FromUnixTimeMilliseconds(1420070400000);

    /// <summary>Versions 1 and 6 count from when the Gregorian calendar started.</summary>
    internal static readonly DateTimeOffset GregorianEpoch = new(1582, 10, 15, 0, 0, 0, TimeSpan.Zero);

    // Like a MongoDB driver: one random value for as long as the program runs, and one counter.
    private static readonly byte[] ProcessRandom = RandomNumberGenerator.GetBytes(5);
    private static int _objectIdCounter = RandomNumberGenerator.GetInt32(1 << 24);

    public static bool UsesTime(IdKind kind) => kind is IdKind.UuidV1 or IdKind.UuidV6 or IdKind.UuidV7
        or IdKind.SqlSequential or IdKind.ObjectId or IdKind.ObjectIdLegacy or IdKind.Ulid or IdKind.Snowflake;

    /// <summary>False when every ID would be the same.</summary>
    public static bool CanMakeMany(IdKind kind, string customHex = "") => kind switch
    {
        IdKind.UuidNil or IdKind.UuidMax or IdKind.UuidV3 or IdKind.UuidV5 or IdKind.UuidV2 => false,
        IdKind.UuidV8 => string.IsNullOrWhiteSpace(customHex),
        _ => true
    };

    public static List<IdValue> Generate(IdRequest request)
    {
        if (request.Count is < 1 or > MaxCount)
            throw new IdOptionException($"The count must be 1 to {MaxCount:N0}.");

        if (request.Kind is IdKind.UuidV3 or IdKind.UuidV5)
        {
            if (request.Names.Count == 0)
                throw new IdOptionException("Type a name to make the ID from.");
            if (request.Names.Count > MaxCount)
                throw new IdOptionException($"There can be at most {MaxCount:N0} names.");
            return request.Names.Select(name => FromName(request.Kind, request.Namespace, name)).ToList();
        }

        var next = CreateSource(request);
        var count = CanMakeMany(request.Kind, request.CustomHex) ? request.Count : 1;
        var ids = new List<IdValue>(count);
        for (var i = 0; i < count; i++)
            ids.Add(next());
        return ids;
    }

    private static Func<IdValue> CreateSource(IdRequest request)
    {
        DateTimeOffset Now() => request.Time ?? DateTimeOffset.UtcNow;

        switch (request.Kind)
        {
            case IdKind.UuidV4:
                return () => Uuid(WithVersion(RandomNumberGenerator.GetBytes(16), 4));

            case IdKind.UuidV7:
            {
                // 12 bits after the time: random at first, then counted up within the same millisecond.
                var clock = new TickCounter(12, () => Milliseconds(Now(), 48));
                return () =>
                {
                    var (time, counter) = clock.Next();
                    var bytes = RandomNumberGenerator.GetBytes(16);
                    WriteUInt48(bytes, time);
                    BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6), (ushort)counter);
                    return Uuid(WithVersion(bytes, 7));
                };
            }

            case IdKind.SqlSequential:
            {
                // SQL Server compares the last 6 bytes first, then the 2 before them.
                var clock = new TickCounter(14, () => Milliseconds(Now(), 48));
                return () =>
                {
                    var (time, counter) = clock.Next();
                    var bytes = RandomNumberGenerator.GetBytes(16);
                    BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(8), (ushort)counter);
                    WriteUInt48(bytes.AsSpan(10), time);
                    return Uuid(WithVersion(bytes, 8));
                };
            }

            case IdKind.UuidV1:
            case IdKind.UuidV6:
            {
                var tail = RandomNumberGenerator.GetBytes(8);
                tail[2] |= 1; // Marks the node as random and not a network card's address.
                var last = -1L;
                return () =>
                {
                    var ticks = (Now() - GregorianEpoch).Ticks;
                    if (ticks is < 0 or >= 1L << 60)
                        throw new IdOptionException("The time must be between the years 1582 and 5236.");
                    last = Math.Max(last + 1, ticks);
                    return Uuid(WriteGregorian(last, tail, request.Kind == IdKind.UuidV6));
                };
            }

            case IdKind.UuidV8:
            {
                var hex = string.Concat(request.CustomHex.Where(c => !char.IsWhiteSpace(c) && c != '-'));
                if (hex.Length == 0)
                    return () => Uuid(WithVersion(RandomNumberGenerator.GetBytes(16), 8));
                if (hex.Length > 32 || !hex.All(char.IsAsciiHexDigit))
                    throw new IdOptionException("The content must be up to 32 hex digits (0-9 and a-f).");
                return () => Uuid(WithVersion(Convert.FromHexString(hex.PadRight(32, '0')), 8));
            }

            case IdKind.UuidNil:
                return () => Uuid(new byte[16]);

            case IdKind.UuidMax:
                return () => Uuid(Enumerable.Repeat((byte)0xFF, 16).ToArray());

            case IdKind.ObjectId:
                return () => ObjectId(Now(), ProcessRandom);

            case IdKind.ObjectIdLegacy:
            {
                if (string.IsNullOrWhiteSpace(request.MachineName))
                    throw new IdOptionException("Type a machine name.");
                if (request.ProcessId is < 0 or > ushort.MaxValue)
                    throw new IdOptionException("The process ID must be 0 to 65535, since it gets 2 bytes.");
                var middle = new byte[5];
                MD5.HashData(Encoding.UTF8.GetBytes(request.MachineName.Trim())).AsSpan(0, 3).CopyTo(middle);
                BinaryPrimitives.WriteUInt16BigEndian(middle.AsSpan(3), (ushort)request.ProcessId);
                return () => ObjectId(Now(), middle);
            }

            case IdKind.Ulid:
            {
                // Within the same millisecond the random part is counted up, as the ULID specification says.
                var last = -1L;
                var random = UInt128.Zero;
                return () =>
                {
                    var time = Milliseconds(Now(), 48);
                    if (time > last)
                    {
                        last = time;
                        random = BinaryPrimitives.ReadUInt128BigEndian(RandomNumberGenerator.GetBytes(16)) >> 48;
                    }
                    else
                        random++;
                    var bytes = new byte[16];
                    // Added, so that a full random part moves the time one step ahead.
                    BinaryPrimitives.WriteUInt128BigEndian(bytes, ((UInt128)(ulong)last << 80) + random);
                    return new IdValue(IdFamily.Ulid, ToCrockford(bytes), bytes);
                };
            }

            case IdKind.NanoId:
            {
                var alphabet = request.NanoAlphabet;
                if (request.NanoLength is < 1 or > MaxNanoLength)
                    throw new IdOptionException($"The length must be 1 to {MaxNanoLength}.");
                if (alphabet.Length < 2 || alphabet.Distinct().Count() != alphabet.Length)
                    throw new IdOptionException("The characters to use must be at least 2, each typed once.");
                if (alphabet.Any(c => c is <= ' ' or > '~'))
                    throw new IdOptionException("Use only plain letters, digits and symbols, without spaces.");
                return () => new IdValue(IdFamily.NanoId,
                    new string(RandomNumberGenerator.GetItems<char>(alphabet, request.NanoLength)), []);
            }

            case IdKind.Snowflake:
            {
                if (request.SnowflakeMachine is < 0 or > 1023)
                    throw new IdOptionException("The machine number must be 0 to 1023.");
                var last = -1L;
                var sequence = 0;
                return () =>
                {
                    var time = (long)Math.Floor((Now() - request.SnowflakeEpoch).TotalMilliseconds);
                    if (time is < 0 or >= 1L << 41)
                        throw new IdOptionException("The time must be after the start date, and at most 69 years after it.");
                    if (time > last)
                        (last, sequence) = (time, 0);
                    else if (++sequence == 1 << 12)
                        (last, sequence) = (last + 1, 0);
                    return Snowflake(last << 22 | (long)request.SnowflakeMachine << 12 | (long)sequence);
                };
            }

            default:
                throw new IdOptionException("This version is only explained here, as almost nothing uses it.");
        }
    }

    private static IdValue FromName(IdKind kind, Guid space, string name)
    {
        byte[] input = [.. space.ToByteArray(bigEndian: true), .. Encoding.UTF8.GetBytes(name)];
        var hash = kind == IdKind.UuidV5 ? SHA1.HashData(input) : MD5.HashData(input);
        return Uuid(WithVersion(hash[..16], kind == IdKind.UuidV5 ? 5 : 3));
    }

    private static IdValue ObjectId(DateTimeOffset time, byte[] middle)
    {
        var seconds = time.ToUnixTimeSeconds();
        if (seconds is < 0 or > uint.MaxValue)
            throw new IdOptionException("The time must be between 1970 and February 2106, where unsigned 32-bit time ends.");
        var bytes = new byte[12];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)seconds);
        middle.CopyTo(bytes, 4);
        var counter = Interlocked.Increment(ref _objectIdCounter);
        (bytes[9], bytes[10], bytes[11]) = ((byte)(counter >> 16), (byte)(counter >> 8), (byte)counter);
        return new IdValue(IdFamily.ObjectId, Convert.ToHexStringLower(bytes), bytes);
    }

    private static byte[] WriteGregorian(long ticks, byte[] tail, bool sortable)
    {
        var bytes = new byte[16];
        if (sortable)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)(ticks >> 28));
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), (ushort)(ticks >> 12));
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6), (ushort)(ticks & 0xFFF));
        }
        else
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)ticks);
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), (ushort)(ticks >> 32));
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6), (ushort)(ticks >> 48));
        }
        tail.CopyTo(bytes, 8);
        return WithVersion(bytes, sortable ? 6 : 1);
    }

    /// <summary>Sets the version digit, and the two bits that mark a standard UUID.</summary>
    private static byte[] WithVersion(byte[] bytes, int version)
    {
        bytes[6] = (byte)(bytes[6] & 0x0F | version << 4);
        bytes[8] = (byte)(bytes[8] & 0x3F | 0x80);
        return bytes;
    }

    private static long Milliseconds(DateTimeOffset time, int bits)
    {
        var value = time.ToUnixTimeMilliseconds();
        return value >= 0 && value < 1L << bits ? value : throw new IdOptionException("The time must be 1970 or later.");
    }

    private static void WriteUInt48(Span<byte> target, long value)
    {
        BinaryPrimitives.WriteUInt16BigEndian(target, (ushort)(value >> 32));
        BinaryPrimitives.WriteUInt32BigEndian(target[2..], (uint)value);
    }

    public static IdValue Uuid(byte[] bytes)
        => new(IdFamily.Uuid, new Guid(bytes, bigEndian: true).ToString("D"), bytes);

    public static IdValue Snowflake(long value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(bytes, value);
        return new IdValue(IdFamily.Snowflake, value.ToString(System.Globalization.CultureInfo.InvariantCulture), bytes);
    }

    /// <summary>16 bytes as 26 characters of 5 bits each. The first one only holds 3.</summary>
    public static string ToCrockford(byte[] bytes)
    {
        var value = BinaryPrimitives.ReadUInt128BigEndian(bytes);
        var text = new char[26];
        for (var i = text.Length - 1; i >= 0; i--, value >>= 5)
            text[i] = Crockford[(int)(value & 31)];
        return new string(text);
    }

    /// <summary>The number of random IDs that gives a 1% chance that two are the same.</summary>
    public static double CountForOnePercentDuplicateChance(double bits)
        => Math.Sqrt(2 * Math.Pow(2, bits) * -Math.Log(.99));

    /// <summary>A time, and a counter that starts at a random value each time the time changes. When the
    /// counter is full the time moves one step ahead, so the order is always kept.</summary>
    private sealed class TickCounter(int bits, Func<long> now)
    {
        private long _last = -1;
        private int _counter;

        public (long Time, int Counter) Next()
        {
            var time = now();
            if (time > _last)
                Restart(time);
            else if (++_counter == 1 << bits)
                Restart(_last + 1);
            return (_last, _counter);
        }

        // In the lower half, to leave room for counting.
        private void Restart(long time) => (_last, _counter) = (time, RandomNumberGenerator.GetInt32(1 << (bits - 1)));
    }
}
