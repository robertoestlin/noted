using System.Buffers.Binary;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Noted.Services;

/// <summary>What the GUID Generator says about a kind of ID.</summary>
public sealed record IdKindInfo(IdKind Kind, string Group, string Name, string Summary, string HowItWorks,
    string[] GoodFor, string[] WatchOut, string Size, string Sorts, string ShowsTime, string BestFor)
{
    public IdFamily Family => Kind switch
    {
        IdKind.ObjectId or IdKind.ObjectIdLegacy => IdFamily.ObjectId,
        IdKind.Ulid => IdFamily.Ulid,
        IdKind.NanoId => IdFamily.NanoId,
        IdKind.Snowflake => IdFamily.Snowflake,
        _ => IdFamily.Uuid
    };

    /// <summary>For where the group isn't shown.</summary>
    public string FullName => Family == IdFamily.Uuid && Kind != IdKind.SqlSequential ? "UUID " + Name : Name;
}

public enum IdTagColor { Green, Blue, Orange, Red }

/// <summary>A short verdict on using a kind of ID for sensitive data.</summary>
public sealed record IdTag(string Text, IdTagColor Color, string Meaning);

public sealed record IdFormat(string Name, Func<IdValue, string> Write);

public static class IdKinds
{
    private const string Common = "UUID / GUID";
    private const string More = "More UUIDs";
    private const string Other = "Other IDs";

    private const string UuidSize = "16 bytes, 36 characters";

    public static readonly IReadOnlyList<IdKindInfo> All =
    [
        new(IdKind.UuidV4, Common, "v4  Random",
            "The usual GUID. It is what Guid.NewGuid() makes.",
            "122 random bits. The other 6 bits say that it is a UUID, and that the version is 4.",
            ["Almost anything that needs a unique ID", "It reveals nothing about when or where it was made"],
            ["The random order slows down inserts in large database indexes", "The age of a row can't be seen from its ID",
                "Microsoft advises against Guid.NewGuid() for passwords and keys"],
            UuidSize, "No", "No", "General use"),

        new(IdKind.UuidV7, Common, "v7  Time-sorted",
            "Starts with the time, so new IDs sort after older ones. In .NET 9 and newer: Guid.CreateVersion7().",
            "48 bits of time in milliseconds, then 74 random bits. Some programs use the first 12 of them to keep the order within one millisecond: "
            + "Noted as a counter, and PostgreSQL 18 for a more exact time.",
            ["Primary keys in new databases, such as PostgreSQL 18 with its uuidv7()", "Lists and logs where the newest should come last"],
            ["Anyone who sees the ID can see when it was made", "SQL Server sorts GUIDs in its own way, so the order is lost there",
                "Guid.CreateVersion7() in .NET 9 doesn't keep the order within one millisecond"],
            UuidSize, "Yes", "To the millisecond", "New databases"),

        new(IdKind.UuidV5, Common, "v5  From a name (SHA-1)",
            "The same namespace and name always give the same ID.",
            "The namespace and the name are hashed with SHA-1, and the first 16 bytes are kept. "
            + "The namespace is a UUID that says what kind of name it is, such as a DNS name or a URL.",
            ["Giving the same thing the same ID in different systems", "Imports that can be run again without making duplicates"],
            ["Anyone who knows the namespace and can guess the name can work out the ID", "\"Example.com\" and \"example.com\" give different IDs"],
            UuidSize, "No", "No", "Repeatable IDs"),

        new(IdKind.SqlSequential, Common, "SQL Server sequential",
            "Places the time where SQL Server looks first when it sorts.",
            "SQL Server compares the last 6 bytes first, then the 2 before them. The time is stored in the last 6 and a counter in the 2 before. "
            + "The idea is often called COMB. It is marked as version 8, as it isn't a layout from the standard.",
            ["Clustered keys of the type uniqueidentifier in SQL Server"],
            ["It only sorts by time in SQL Server, not as text or in other databases", "Anyone who sees the ID can see when it was made",
                "It has 60 random bits, fewer than v4, but they only need to be unique within one millisecond",
                "It isn't the same as NEWSEQUENTIALID() in SQL Server, whose next value can be guessed according to Microsoft"],
            UuidSize, "Only in SQL Server", "To the millisecond", "SQL Server keys"),

        new(IdKind.UuidV1, More, "v1  Time and node",
            "The original version, from the time when a network card's address was used to make IDs unique.",
            "60 bits of time in steps of 100 nanoseconds since 1582, a clock sequence and a 48-bit node. "
            + "The node was the address of the network card. Noted always uses a random one, never yours.",
            ["Working with older systems that expect it, such as Cassandra's timeuuid"],
            ["It doesn't sort by time, as the lowest digits of the time come first", "IDs from other programs can reveal which computer made them"],
            UuidSize, "No", "To 100 ns", "Older systems"),

        new(IdKind.UuidV3, More, "v3  From a name (MD5)",
            "Like v5, but with the older MD5 hash.",
            "The namespace and the name are hashed with MD5, which gives exactly 16 bytes.",
            ["Matching IDs that were already made with v3"],
            ["Choose v5 for anything new", "Anyone who knows the namespace and can guess the name can work out the ID"],
            UuidSize, "No", "No", "Matching old v3 IDs"),

        new(IdKind.UuidV6, More, "v6  Sortable v1",
            "Version 1 with the time turned around, so that it sorts.",
            "The same time, clock sequence and node as v1, but with the highest digits of the time first.",
            ["Systems that use v1 today and want sorted IDs"],
            ["Choose v7 if you don't have v1 already", "Anyone who sees the ID can see when it was made"],
            UuidSize, "Yes", "To 100 ns", "Moving on from v1"),

        new(IdKind.UuidV2, More, "v2  DCE Security",
            "Almost never used. Explained here, and recognized in Inspect, but not generated.",
            "Version 1 with part of the time replaced by a user or group number.",
            ["Nothing new. It was made for an old security system called DCE"],
            ["Only 64 different IDs about every 7 minutes, for each user and computer", "The UUID standard leaves out how it works"],
            UuidSize, "No", "To about 7 minutes", "Nothing new"),

        new(IdKind.UuidV8, More, "v8  Own content",
            "You decide what is in it. Only the version and variant are fixed.",
            "122 bits of your own, for example a time, a customer number and some random bits.",
            ["Packing your own data in something that is still a valid UUID"],
            ["Nothing makes it unique, that is up to you", "Other programs can't know what it means"],
            UuidSize, "Up to you", "Up to you", "Special layouts"),

        new(IdKind.UuidNil, More, "Nil  All zeros",
            "A special value in the UUID standard, not a version. The same as Guid.Empty.",
            "All 128 bits are 0.",
            ["Saying that there is no ID"],
            ["Finding it in a database often means that someone forgot to set the ID"],
            UuidSize, "First", "No", "\"No ID\""),

        new(IdKind.UuidMax, More, "Max  All ones",
            "A special value, added to the UUID standard in 2024. The highest UUID there is. In .NET 9 and newer: Guid.AllBitsSet.",
            "All 128 bits are 1.",
            ["Marking the end of a range or a list"],
            ["Older programs may not see it as a valid UUID"],
            UuidSize, "Last", "No", "End marker"),

        new(IdKind.ObjectId, Other, "MongoDB ObjectId, new",
            "What current MongoDB drivers make for _id. The drivers changed to it between 2019 and 2021, see the versions below.",
            "4 bytes of time in seconds, a 5-byte random value chosen once each time a program starts, and a 3-byte counter with a random start.",
            ["Documents in MongoDB", "It is smaller than a UUID and roughly sorted by time",
                "It reveals nothing about the computer"],
            ["Anyone who sees the ID can see when it was made, and can work out others made around the same time",
                "Within one second, IDs from different programs are not in order", "The time runs out in February 2106, the unsigned sibling of the Y2K38 problem, see below"],
            "12 bytes, 24 characters", "Roughly", "To the second", "MongoDB"),

        new(IdKind.ObjectIdLegacy, Other, "MongoDB ObjectId, old",
            "What MongoDB drivers made before they changed between 2019 and 2021, see the versions below. You still find them in older data.",
            "4 bytes of time in seconds, 3 bytes for the computer, 2 bytes of process ID and a 3-byte counter with a random start. "
            + "What the 3 bytes for the computer were made from depends on the driver, see below. Noted does it like the Python driver 3.7.",
            ["Understanding older data, or making test data that looks like it", "With some drivers, an ID can be traced to a computer and a process"],
            ["Cloned computers can have the same name, and programs in containers often have the same process ID, which raises the risk of duplicates",
                "Each driver did it in its own way, and some computers don't allow the MD5 hash that some drivers used",
                "The old drivers read the time as a signed number, so for them it runs out already in January 2038, see below",
                "With some drivers, it reveals something about the computer", "Anyone who sees the ID can work out others made around the same time"],
            "12 bytes, 24 characters", "Roughly", "To the second", "Older MongoDB data"),

        new(IdKind.Ulid, Other, "ULID",
            "Like UUID v7, but shorter as text and easier to read.",
            "48 bits of time in milliseconds and 80 random bits, written with digits and letters. I, L, O and U are not used. "
            + "Several in the same millisecond are counted up by one.",
            ["IDs that people read, copy or type", "Sorting as plain text"],
            ["It isn't in UUID format, so databases often store it as text", "Anyone who sees the ID can see when it was made",
                "Several made in the same millisecond are easy to guess from each other"],
            "16 bytes, 26 characters", "Yes", "To the millisecond", "Readable, sorted IDs"),

        new(IdKind.NanoId, Other, "NanoID",
            "Short random text that fits in a web address.",
            "Each character is picked at random. 21 characters from 64 possible give 126 random bits, a little more than UUID v4. "
            + "How hard it is to guess depends on both the length and the characters, so the tag above follows your choices.",
            ["Short links and public IDs in web addresses", "You choose the length and the characters"],
            ["It doesn't sort by time", "Shorter IDs or fewer characters are easier to guess, and raise the risk of duplicates",
                "Databases treat upper and lower case as the same in some settings"],
            "21 characters", "No", "No", "Web addresses"),

        new(IdKind.Snowflake, Other, "Snowflake",
            "A 64-bit number, first made by Twitter for its posts. Others use it too, such as Discord for its messages, with their own start date.",
            "41 bits of time in milliseconds from a chosen start date, 10 bits of machine number and 12 bits of sequence. "
            + "Each machine can make 4,096 in a millisecond.",
            ["Systems that make very many IDs", "It fits in a normal long or bigint column, half the size of a UUID"],
            ["Every machine needs its own number, or there will be duplicates", "JavaScript can't hold it exactly as a number, so send it as text",
                "Anyone who sees the ID can see when it was made, and can work out others made around the same time", "The time runs out 69 years after the start date"],
            "8 bytes, up to 19 digits", "Yes", "To the millisecond", "Very large systems")
    ];

    /// <summary>When the ObjectId changed. Checked in the source code of each version.</summary>
    public static readonly (string Program, string Old, string ComputerPart, string New)[] ObjectIdHistory =
    [
        ("MongoDB", "MongoDB 2.6 and older", "Random, mixed with the process ID", "MongoDB 3.0 (2015) and newer"),
        ("Python driver (PyMongo)", "Driver 3.7 and older", "MD5 hash of the computer's name", "Driver 3.8 (2019) and newer"),
        ("Java driver", "Driver 3.9 and older", "Hash of the network cards", "Driver 3.10 (2019) and newer"),
        ("C# / .NET driver", "Driver 2.10 and older", "Hash of the computer's name", "Driver 2.11 (2020) and newer"),
        ("Node.js driver", "Driver 3.7 and older", "Random number", "Driver 4.0 (2021) and newer")
    ];

    public const string ObjectIdHistoryText =
        "MongoDB and its drivers have separate version numbers. The ID is normally made by the driver, so the version of the driver is what matters. "
        + "MongoDB's specification for the drivers changed in July 2018, and the drivers followed one by one. "
        + "A new MongoDB version can still get old ObjectIds from a program with an old driver.";

    public const string Year2106Title = "Year 2106, the sibling of Y2K38";

    /// <summary>Signed or unsigned was checked in the source code of the drivers in <see cref="ObjectIdHistory"/>.</summary>
    public const string Year2106Text =
        "An ObjectId stores the time as a 32-bit number of seconds since 1970. Read as unsigned, as MongoDB's specification says, it lasts until 7 February 2106. "
        + "This is a sibling of the Y2K38 problem, also called the Epochalypse: a signed 32-bit number uses one bit for plus or minus, "
        + "so it only reaches half as far, to 19 January 2038. One second later it jumps back to 1901. "
        + "The drivers with the old layout read it as signed, and the ones with the new layout as unsigned.";

    private static readonly IdTag Secure = new("Secure", IdTagColor.Green, "Can't be guessed in practice, and reveals nothing.");
    private static readonly IdTag InternalUse = new("Internal use", IdTagColor.Blue,
        "A good key inside the system. Use another ID where outsiders can see it.");
    private static readonly IdTag ShowsTime = new("Shows time", IdTagColor.Orange, "Hard to guess, but anyone who sees the ID can see when it was made.");
    private static readonly IdTag Predictable = new("Predictable", IdTagColor.Red,
        "Others can be worked out from one ID, or from the name it was made from.");

    public static readonly IReadOnlyList<IdTag> Tags = [Secure, InternalUse, ShowsTime, Predictable];

    /// <summary>Empty for the kinds where it depends on the content, or that aren't real IDs.</summary>
    public static IReadOnlyList<IdTag> TagsOf(IdKind kind) => kind switch
    {
        IdKind.UuidV4 or IdKind.NanoId => [Secure],
        IdKind.UuidV7 or IdKind.Ulid => [ShowsTime],
        IdKind.SqlSequential => [ShowsTime, InternalUse],
        IdKind.ObjectId or IdKind.Snowflake => [Predictable, InternalUse],
        IdKind.ObjectIdLegacy or IdKind.UuidV1 or IdKind.UuidV2 or IdKind.UuidV3 or IdKind.UuidV5 or IdKind.UuidV6 => [Predictable],
        _ => []
    };

    /// <summary>A good margin above <see cref="ShortNanoBits"/>.</summary>
    public const int SecureNanoBits = 100;
    /// <summary>The least that OWASP accepts for the ID of a login session.</summary>
    public const int ShortNanoBits = 64;

    /// <summary>The tag for a NanoID with the chosen length and characters.</summary>
    public static IdTag NanoTag(double randomBits) => randomBits switch
    {
        >= SecureNanoBits => Secure,
        >= ShortNanoBits => new("Short", IdTagColor.Orange, $"Hard to guess, but with less margin. {SecureNanoBits} random bits or more is better."),
        _ => new("Too short", IdTagColor.Red, $"Can be guessed. It has fewer than {ShortNanoBits} random bits, the least that OWASP accepts for login sessions.")
    };

    public static IdKindInfo Get(IdKind kind) => All.First(info => info.Kind == kind);

    public static readonly (string Title, string Text)[] Traps =
    [
        ("SQL Server sorts GUIDs in its own order",
            "It starts with the last 6 bytes. UUID v7 has its time at the start, so in SQL Server it is as unsorted as v4. Use SQL Server sequential there."),
        (".NET changes the byte order",
            "Guid.ToByteArray() turns around the bytes in the first three groups. In .NET 8 and newer, use ToByteArray(bigEndian: true) when other systems will read the bytes, "
            + "and new Guid(bytes, bigEndian: true) to read them back."),
        ("MongoDB has two ways to store a UUID",
            "Binary subtype 4 is the standard one. In the older subtype 3, the C#, Java and Python drivers each used their own byte order. "
            + "If the digits look mixed up, it is often subtype 3 read the wrong way."),
        ("An ID is not a password",
            "IDs end up in logs, links and lists, and many kinds can be guessed. Always check that the user is allowed to see what the ID points to. "
            + "The UUID standard (RFC 9562) says that knowing a UUID must never be enough to get access, and recommends v4 where security matters."),
        ("Upper and lower case",
            "A UUID or an ObjectId is the same in upper and lower case, but not when it is compared as text. Write new ones in lower case.")
    ];

    // ---- Formats ----

    private static string D(IdValue id) => id.Text;

    private static readonly Dictionary<IdFamily, IdFormat[]> FormatsByFamily = new()
    {
        [IdFamily.Uuid] =
        [
            new("Lower case, dashes", D),
            new("Lower case, no dashes", id => id.Text.Replace("-", "")),
            new("Upper case, dashes", id => id.Text.ToUpperInvariant()),
            new("Upper case, no dashes", id => id.Text.Replace("-", "").ToUpperInvariant()),
            new("Braces", id => $"{{{id.Text}}}"),
            new("C#: new Guid(\"...\")", id => $"new Guid(\"{id.Text}\")"),
            new("MongoDB: UUID(\"...\")", id => $"UUID(\"{id.Text}\")"),
            new("URN", id => "urn:uuid:" + id.Text),
            new("Base64, standard byte order", id => Convert.ToBase64String(id.Bytes)),
            new("Base64, .NET byte order", id => Convert.ToBase64String(IdInspector.SwapDotNetOrder(id.Bytes)))
        ],
        [IdFamily.ObjectId] =
        [
            new("24 hex digits", D),
            new("MongoDB: ObjectId(\"...\")", id => $"ObjectId(\"{id.Text}\")"),
            new("C#: new ObjectId(\"...\")", id => $"new ObjectId(\"{id.Text}\")"),
            new("JSON: {\"$oid\": \"...\"}", id => $"{{\"$oid\": \"{id.Text}\"}}")
        ],
        [IdFamily.Ulid] =
        [
            new("Upper case", D),
            new("Lower case", id => id.Text.ToLowerInvariant()),
            new("As a UUID", id => IdGenerator.Uuid(id.Bytes).Text)
        ],
        [IdFamily.NanoId] = [new("Text", D)],
        [IdFamily.Snowflake] =
        [
            new("Number", D),
            new("Hex", id => "0x" + BinaryPrimitives.ReadInt64BigEndian(id.Bytes).ToString("x16")),
            new("C#: 123L", id => id.Text + "L")
        ]
    };

    public static IReadOnlyList<IdFormat> Formats(IdFamily family) => FormatsByFamily[family];

    public static readonly string[] ListStyles = ["One per line", "Commas", "'Quoted', for SQL", "JSON list"];

    public static string WriteList(IReadOnlyList<string> ids, int style) => style switch
    {
        1 => string.Join(", ", ids),
        2 => string.Join("," + Environment.NewLine, ids.Select(id => $"'{id.Replace("'", "''")}'")),
        3 => JsonSerializer.Serialize(ids, JsonListOptions),
        _ => string.Join(Environment.NewLine, ids)
    };

    private static readonly JsonSerializerOptions JsonListOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
}
