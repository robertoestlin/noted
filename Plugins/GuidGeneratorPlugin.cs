using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Noted.Services;

namespace Noted;

public partial class MainWindow
{
    private GuidGeneratorWindow? _guidGeneratorWindow;

    /// <param name="inspect">An ID to open in Inspect.</param>
    private void ShowGuidGenerator(string? inspect = null)
    {
        if (_guidGeneratorWindow == null)
        {
            _guidGeneratorWindow = new GuidGeneratorWindow(InsertTextAtCursor) { Owner = this };
            _guidGeneratorWindow.Closed += (_, _) => _guidGeneratorWindow = null;
            _guidGeneratorWindow.Show();
        }
        else
        {
            if (_guidGeneratorWindow.WindowState == WindowState.Minimized)
                _guidGeneratorWindow.WindowState = WindowState.Normal;
            _guidGeneratorWindow.Activate();
        }

        if (inspect != null)
            _guidGeneratorWindow.Inspect(inspect);
    }

    /// <summary>Replaces the selected text on the page that is open. False when no page is open.</summary>
    private bool InsertTextAtCursor(string text)
    {
        if (GetActiveEditorTabDocument()?.Editor is not { Document: not null } editor)
            return false;

        var start = editor.SelectionStart;
        editor.Document.Replace(start, editor.SelectionLength, text);
        editor.Select(start + text.Length, 0);
        editor.TextArea.Caret.BringCaretToView();
        return true;
    }
}

/// <summary>The last format and list style, in <c>plugin-guid-generator.json</c>.</summary>
internal sealed class GuidGeneratorState
{
    /// <summary>The name of the format for each family of IDs.</summary>
    public Dictionary<string, string> Formats { get; set; } = [];
    public int ListStyle { get; set; }

    private static string FilePath => Path.Combine(DataFolder.Current, "plugin-guid-generator.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static GuidGeneratorState Load()
    {
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<GuidGeneratorState>(File.ReadAllText(FilePath)) is { } state)
            {
                state.Formats ??= [];
                return state;
            }
        }
        catch
        {
            // Not worth a message. The window starts with the normal choices.
        }
        return new GuidGeneratorState();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DataFolder.Current);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch
        {
            // Only the last choices are lost.
        }
    }
}

internal sealed class GuidGeneratorWindow : Window
{
    private static readonly FontFamily Mono = new("Consolas, Courier New");
    private const string OwnChoice = "Own";

    private static readonly (string Name, string Characters)[] Alphabets =
    [
        ("Safe in web addresses (64)", IdGenerator.UrlAlphabet),
        ("Letters and digits (62)", "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"),
        ("Lower case and digits (36)", "0123456789abcdefghijklmnopqrstuvwxyz"),
        ("Hard to mix up (31)", "23456789abcdefghjkmnpqrstuvwxyz"),
        ("Digits (10)", "0123456789"),
        (OwnChoice, "")
    ];

    private readonly Func<string, bool> _insert;
    private readonly GuidGeneratorState _state = GuidGeneratorState.Load();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly TabControl _tabs = new();

    // Generate
    private readonly ListBox _kinds = new() { Width = 335, Margin = new Thickness(0, 0, 14, 0) };
    private readonly TextBlock _title = new() { FontSize = 18, FontWeight = FontWeights.SemiBold };
    private readonly StackPanel _titleTags = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock _summary = Text("", ThemeBrushes.DimGray, new Thickness(0, 2, 0, 10));
    private readonly StackPanel _options = new();
    private readonly List<(FrameworkElement Row, Func<IdKind, bool> Applies)> _optionRows = [];
    private readonly StackPanel _makePanel = new();
    private readonly TextBox _result = new()
    {
        FontFamily = Mono, FontSize = 14, IsReadOnly = true, AcceptsReturn = true, Padding = new Thickness(4),
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        MaxHeight = 170, Margin = new Thickness(0, 10, 0, 0)
    };
    private readonly Button _copy = MakeButton("Copy");
    private readonly Button _insertButton = MakeButton("Insert in Note");
    private readonly StackPanel _explanation = new() { Margin = new Thickness(0, 14, 0, 0) };
    private readonly ScrollViewer _generateScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    private readonly TextBox _time = MakeBox(190);
    private readonly ComboBox _timeZone = MakeCombo(75, "Local", "UTC");
    private readonly ComboBox _namespace = MakeCombo(150, "DNS name", "URL", "OID", "X.500", OwnChoice);
    private readonly TextBox _ownNamespace = MakeBox(300);
    private readonly TextBox _names = MakeBox(460, "www.example.com");
    private readonly TextBox _customHex = MakeBox(300);
    private readonly TextBox _machineName = MakeBox(190, "db-server-01");
    private readonly TextBox _processId = MakeBox(75, "4242");
    private readonly TextBox _nanoLength = MakeBox(75, "21");
    private readonly ComboBox _nanoAlphabet = MakeCombo(190, [.. Alphabets.Select(a => a.Name)]);
    private readonly TextBox _ownAlphabet = MakeBox(460);
    private readonly TextBox _snowflakeMachine = MakeBox(75, "1");
    private readonly ComboBox _snowflakeEpoch = MakeCombo(190, "X (Twitter), 2010-11-04", "Discord, 2015-01-01", OwnChoice);
    private readonly TextBox _ownEpoch = MakeBox(190, "2020-01-01");
    private readonly ComboBox _format = MakeCombo(230);
    private readonly TextBox _count = MakeBox(75, "1");
    private readonly ComboBox _listStyle = MakeCombo(150, IdKinds.ListStyles);
    private FrameworkElement? _listStyleRow;

    private IdKind _kind;
    private List<IdValue> _ids = [];
    private DateTimeOffset _epoch = IdGenerator.TwitterEpoch;
    private bool _changing = true;

    // Inspect
    private readonly TextBox _inspectInput = new() { FontFamily = Mono, FontSize = 15, Padding = new Thickness(4) };
    private readonly StackPanel _inspectResult = new() { Margin = new Thickness(0, 12, 8, 0) };

    public GuidGeneratorWindow(Func<string, bool> insert)
    {
        _insert = insert;
        Title = "GUID Generator";
        Width = 1120;
        Height = 820;
        MinWidth = 800;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var close = MakeButton("Close");
        close.IsCancel = true;
        close.Click += (_, _) => Close();
        var bottom = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(close, Dock.Right);
        bottom.Children.Add(close);
        bottom.Children.Add(_status);

        var root = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        root.Children.Add(_tabs);
        Content = root;

        _tabs.Items.Add(new TabItem { Header = "Generate", Content = BuildGenerate() });
        _tabs.Items.Add(new TabItem { Header = "Inspect", Content = BuildInspect() });
        _tabs.Items.Add(new TabItem { Header = "Compare", Content = BuildCompare() });
        _tabs.SelectionChanged += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, _tabs))
                SetStatus("");
        };

        _changing = false;
        // Always starts on the most common kind. The format is remembered, but not the kind.
        _kinds.SelectedItem = _kinds.Items.OfType<ListBoxItem>().First(item => item.Tag is IdKind.UuidV4);
    }

    public void Inspect(string id)
    {
        _tabs.SelectedIndex = 1;
        _inspectInput.Text = id;
    }

    private void SetStatus(string message, bool error = false)
    {
        _status.Text = message;
        _status.Foreground = error ? ThemeBrushes.IndianRed : ThemeBrushes.DimGray;
    }

    // ---- Generate ----

    private UIElement BuildGenerate()
    {
        string? group = null;
        foreach (var info in IdKinds.All)
        {
            if (info.Group != group)
            {
                _kinds.Items.Add(new ListBoxItem
                {
                    Content = new TextBlock { Text = info.Group, FontWeight = FontWeights.SemiBold, Foreground = ThemeBrushes.DimGray },
                    IsEnabled = false,
                    Margin = new Thickness(0, group == null ? 2 : 10, 0, 2)
                });
                group = info.Group;
            }
            var item = new ListBoxItem { Content = NameWithTag(info, info.Name), Tag = info.Kind, Padding = new Thickness(12, 3, 4, 3) };
            TextSearch.SetText(item, info.Name);
            System.Windows.Automation.AutomationProperties.SetName(item, info.Name);
            _kinds.Items.Add(item);
        }
        _kinds.SelectionChanged += (_, _) =>
        {
            if (_kinds.SelectedItem is ListBoxItem { Tag: IdKind kind })
                ShowKind(kind);
        };

        AddOption("Time", IdGenerator.UsesTime, "Empty means now. Example: 2027-01-31 14:30:00", _time, _timeZone);
        AddOption("Namespace", k => k is IdKind.UuidV3 or IdKind.UuidV5, "Own can be any UUID", _namespace, _ownNamespace);
        AddOption("Names", k => k is IdKind.UuidV3 or IdKind.UuidV5, "One per line. Spaces at the ends are ignored", _names);
        AddOption("Content", k => k == IdKind.UuidV8, "Up to 32 hex digits. Empty means random", _customHex);
        AddOption("Machine name", k => k == IdKind.ObjectIdLegacy, "Made up. Your computer's name is never used", _machineName);
        AddOption("Process ID", k => k == IdKind.ObjectIdLegacy, "0 to 65535", _processId);
        AddOption("Length", k => k == IdKind.NanoId, $"1 to {IdGenerator.MaxNanoLength}", _nanoLength);
        AddOption("Characters", k => k == IdKind.NanoId, "", _nanoAlphabet, _ownAlphabet);
        AddOption("Machine number", k => k == IdKind.Snowflake, "0 to 1023", _snowflakeMachine);
        AddOption("Start date", k => k == IdKind.Snowflake, "", _snowflakeEpoch, _ownEpoch);
        AddOption("Format", _ => true, "", _format);
        AddOption("Count", k => IdGenerator.CanMakeMany(k), $"1 to {IdGenerator.MaxCount:N0}", _count);
        AddOption("List as", _ => false, "", _listStyle);
        _listStyleRow = _optionRows[^1].Row;

        _names.AcceptsReturn = true;
        _names.MinLines = 2;
        _names.MaxLines = 6;
        _names.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;

        foreach (var box in new[]
                 {
                     _time, _ownNamespace, _names, _customHex, _machineName, _processId, _nanoLength, _ownAlphabet,
                     _snowflakeMachine, _ownEpoch, _count
                 })
            box.TextChanged += (_, _) => Generate();
        foreach (var combo in new[] { _timeZone, _namespace, _nanoAlphabet, _snowflakeEpoch })
            combo.SelectionChanged += (_, _) => Generate();
        _format.SelectionChanged += (_, _) =>
        {
            if (_changing || _format.SelectedItem is not string name)
                return;
            _state.Formats[IdKinds.Get(_kind).Family.ToString()] = name;
            _state.Save();
            ShowResult();
        };
        _listStyle.SelectedIndex = Math.Clamp(_state.ListStyle, 0, IdKinds.ListStyles.Length - 1);
        _listStyle.SelectionChanged += (_, _) =>
        {
            _state.ListStyle = _listStyle.SelectedIndex;
            _state.Save();
            ShowResult();
        };

        var generate = MakeButton("Generate");
        generate.IsDefault = true;
        generate.Click += (_, _) => Generate();
        _copy.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(_result.Text);
                SetStatus(_ids.Count == 1 ? "Copied." : $"Copied {_ids.Count:N0} IDs.");
            }
            catch (Exception ex)
            {
                SetStatus($"Copy failed: {ex.Message}", error: true);
            }
        };
        _insertButton.Click += (_, _) =>
        {
            if (_insert(_result.Text))
                SetStatus(_ids.Count == 1 ? "Inserted in the note." : $"Inserted {_ids.Count:N0} IDs in the note.");
            else
                SetStatus("Open a note first.", error: true);
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(generate);
        buttons.Children.Add(_copy);
        buttons.Children.Add(_insertButton);

        _makePanel.Children.Add(_options);
        _makePanel.Children.Add(buttons);
        _makePanel.Children.Add(_result);

        var right = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(_title);
        titleRow.Children.Add(_titleTags);
        right.Children.Add(titleRow);
        right.Children.Add(_summary);
        right.Children.Add(_makePanel);
        right.Children.Add(_explanation);
        _generateScroll.Content = right;

        var page = new DockPanel { Margin = new Thickness(8) };
        var left = new DockPanel();
        var caption = Text("The tags are about sensitive data. Point at one to see why.", ThemeBrushes.DimGray, new Thickness(2, 6, 14, 0));
        caption.Width = 329;
        DockPanel.SetDock(caption, Dock.Bottom);
        left.Children.Add(caption);
        left.Children.Add(_kinds);
        DockPanel.SetDock(left, Dock.Left);
        page.Children.Add(left);
        page.Children.Add(_generateScroll);
        return page;
    }

    private void AddOption(string label, Func<IdKind, bool> applies, string hint, params FrameworkElement[] controls)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var name = new TextBlock { Text = label, Width = 110, Margin = new Thickness(0, 4, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        row.Children.Add(name);
        var fields = new WrapPanel();
        foreach (var control in controls)
        {
            control.Margin = new Thickness(0, 0, 8, 0);
            System.Windows.Automation.AutomationProperties.SetName(control, label);
            fields.Children.Add(control);
        }
        if (hint.Length > 0)
            fields.Children.Add(new TextBlock { Text = hint, Foreground = ThemeBrushes.DimGray, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(fields);
        _options.Children.Add(row);
        _optionRows.Add((row, applies));
    }

    private void ShowKind(IdKind kind)
    {
        _kind = kind;

        var info = IdKinds.Get(kind);
        _title.Text = info.FullName;
        _summary.Text = info.Summary;
        foreach (var (row, applies) in _optionRows)
            row.Visibility = applies(kind) ? Visibility.Visible : Visibility.Collapsed;

        _changing = true;
        var formats = IdKinds.Formats(info.Family);
        _format.ItemsSource = formats.Select(f => f.Name).ToList();
        _state.Formats.TryGetValue(info.Family.ToString(), out var saved);
        _format.SelectedItem = formats.FirstOrDefault(f => f.Name == saved)?.Name ?? formats[0].Name;
        _changing = false;

        _generateScroll.ScrollToTop();
        Generate();
    }

    private void Generate()
    {
        if (_changing)
            return;

        ShowIf(_ownNamespace, IsOwn(_namespace));
        ShowIf(_ownAlphabet, IsOwn(_nanoAlphabet));
        ShowIf(_ownEpoch, IsOwn(_snowflakeEpoch));
        _count.IsEnabled = IdGenerator.CanMakeMany(_kind, _customHex.Text);

        // This one is only explained, with an example.
        ShowIf(_makePanel, _kind != IdKind.UuidV2);
        if (_kind == IdKind.UuidV2)
        {
            _ids = [IdGenerator.Uuid(new Guid("000003e8-7dec-21d0-a700-00a0c91e6bf6").ToByteArray(bigEndian: true))];
            SetStatus("");
            ShowResult();
            return;
        }

        try
        {
            _ids = IdGenerator.Generate(ReadRequest());
            SetStatus("");
        }
        catch (IdOptionException ex)
        {
            _ids = [];
            SetStatus(ex.Message, error: true);
        }
        ShowResult();

        static bool IsOwn(ComboBox combo) => (string?)combo.SelectedItem == OwnChoice;
        static void ShowIf(UIElement element, bool show) => element.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Only reads the fields that are shown, so that a mistake in a hidden one doesn't matter.</summary>
    private IdRequest ReadRequest()
    {
        var named = _kind is IdKind.UuidV3 or IdKind.UuidV5;
        var snowflake = _kind == IdKind.Snowflake;
        _epoch = !snowflake ? _epoch : _snowflakeEpoch.SelectedIndex switch
        {
            0 => IdGenerator.TwitterEpoch,
            1 => IdGenerator.DiscordEpoch,
            _ => ParseTime(_ownEpoch.Text, utc: true) ?? throw new IdOptionException("Type a start date, for example 2020-01-01.")
        };

        return new IdRequest
        {
            Kind = _kind,
            Count = _count.IsEnabled ? ParseNumber(_count.Text, "count") : 1,
            Time = IdGenerator.UsesTime(_kind) ? ParseTime(_time.Text, _timeZone.SelectedIndex == 1) : null,
            Namespace = !named ? default : _namespace.SelectedIndex switch
            {
                0 => IdGenerator.DnsNamespace,
                1 => IdGenerator.UrlNamespace,
                2 => IdGenerator.OidNamespace,
                3 => IdGenerator.X500Namespace,
                _ => Guid.TryParse(_ownNamespace.Text, out var own) ? own : throw new IdOptionException("The namespace must be a UUID.")
            },
            Names = _names.Text.Split('\n').Select(name => name.Trim()).Where(name => name.Length > 0).ToList(),
            CustomHex = _customHex.Text,
            MachineName = _machineName.Text,
            ProcessId = _kind == IdKind.ObjectIdLegacy ? ParseNumber(_processId.Text, "process ID") : 0,
            NanoLength = _kind == IdKind.NanoId ? ParseNumber(_nanoLength.Text, "length") : 21,
            NanoAlphabet = CurrentAlphabet,
            SnowflakeMachine = snowflake ? ParseNumber(_snowflakeMachine.Text, "machine number") : 0,
            SnowflakeEpoch = _epoch
        };
    }

    private string CurrentAlphabet
        => Alphabets[_nanoAlphabet.SelectedIndex] is { Name: not OwnChoice } preset ? preset.Characters : _ownAlphabet.Text;

    private static int ParseNumber(string text, string name)
        => int.TryParse(text.Trim(), NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new IdOptionException($"The {name} must be a whole number.");

    private static DateTimeOffset? ParseTime(string text, bool utc)
    {
        text = text.Trim().Replace('T', ' ');
        if (text.Length == 0)
            return null;
        string[] formats = ["yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss.FFFFFFF"];
        if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            try
            {
                return new DateTimeOffset(DateTime.SpecifyKind(time, utc ? DateTimeKind.Utc : DateTimeKind.Local));
            }
            catch (ArgumentOutOfRangeException)
            {
                // The first or last day of the calendar, moved outside it by the time zone.
            }
        }
        throw new IdOptionException("The time must look like 2027-01-31 or 2027-01-31 14:30:00.");
    }

    private void ShowResult()
    {
        if (_changing)
            return;

        var info = IdKinds.Get(_kind);
        var format = IdKinds.Formats(info.Family).First(f => f.Name == (string)_format.SelectedItem);
        _listStyleRow!.Visibility = _ids.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        _result.Text = _ids.Count > 1
            ? IdKinds.WriteList(_ids.Select(format.Write).ToList(), _listStyle.SelectedIndex)
            : _ids.Count == 1 ? format.Write(_ids[0]) : "";
        _copy.Content = _ids.Count > 1 ? "Copy All" : "Copy";
        _copy.IsEnabled = _insertButton.IsEnabled = _ids.Count > 0;

        // The list shows the tags of each kind in general, and the title those of the NanoID with the chosen settings.
        _titleTags.Children.Clear();
        var titleTags = _kind != IdKind.NanoId ? IdKinds.TagsOf(_kind) : _ids.Count > 0 ? [IdKinds.NanoTag(RandomBits())] : [];
        foreach (var tag in titleTags)
            _titleTags.Children.Add(MakeTag(tag));

        _explanation.Children.Clear();
        if (_ids.Count > 0)
        {
            _explanation.Children.Add(Heading(_kind == IdKind.UuidV2 ? "An example, part by part"
                : _ids.Count > 1 ? "The first one, part by part" : "Part by part"));
            _explanation.Children.Add(BuildReading(IdInspector.Explain(_kind, _ids[0], _epoch)));
        }

        _explanation.Children.Add(Heading("How it works"));
        _explanation.Children.Add(Text(info.HowItWorks));
        if (DuplicateRisk() is { } risk)
            _explanation.Children.Add(Text(risk, margin: new Thickness(0, 6, 0, 0)));
        if (info.Family == IdFamily.ObjectId)
        {
            _explanation.Children.Add(Heading("When it changed"));
            _explanation.Children.Add(BuildObjectIdHistory());
        }
        _explanation.Children.Add(Heading("Good for"));
        _explanation.Children.Add(BuildList(info.GoodFor, "+", ThemeBrushes.Rgb(20, 115, 45)));
        _explanation.Children.Add(Heading("Watch out for"));
        _explanation.Children.Add(BuildList(info.WatchOut, "!", ThemeBrushes.Rgb(180, 85, 0)));
        if (info.Family == IdFamily.ObjectId)
        {
            _explanation.Children.Add(Heading(IdKinds.Year2106Title));
            _explanation.Children.Add(Text(IdKinds.Year2106Text));
        }
    }

    /// <summary>For the kinds that are random all through.</summary>
    private double RandomBits() => _kind == IdKind.UuidV4 ? 122 : _ids[0].Text.Length * Math.Log2(CurrentAlphabet.Length);

    private string? DuplicateRisk()
    {
        if (_ids.Count == 0 || _kind is not (IdKind.UuidV4 or IdKind.NanoId))
            return null;
        var bits = RandomBits();
        var text = $"These have {Math.Floor(bits):0} random bits. You would need about {Words(IdGenerator.CountForOnePercentDuplicateChance(bits))} "
            + "of them for a 1% chance that two are the same.";
        return bits >= IdKinds.SecureNanoBits
            ? text
            : text + $" With these characters, use a length of at least {Math.Ceiling(IdKinds.SecureNanoBits / Math.Log2(CurrentAlphabet.Length)):0} to make it secure.";

        static string Words(double number)
        {
            (double Size, string Name)[] sizes =
                [(1e18, "billion billion"), (1e15, "million billion"), (1e12, "thousand billion"), (1e9, "billion"), (1e6, "million")];
            if (number >= 1e21)
                return $"10^{Math.Floor(Math.Log10(number)):0}";
            foreach (var (size, name) in sizes)
            {
                if (number >= size)
                    return $"{(number / size).ToString("N0", CultureInfo.InvariantCulture)} {name}";
            }
            return Math.Max(1, number).ToString("N0", CultureInfo.InvariantCulture);
        }
    }

    // ---- Inspect ----

    private UIElement BuildInspect()
    {
        _inspectInput.TextChanged += (_, _) => ShowInspected();
        System.Windows.Automation.AutomationProperties.SetName(_inspectInput, "ID to inspect");
        var top = new StackPanel();
        top.Children.Add(Text("Paste an ID to see what it is made of. ObjectId(\"...\"), new Guid(\"...\"), braces and Base64 work too.",
            ThemeBrushes.DimGray, new Thickness(0, 0, 0, 8)));
        top.Children.Add(_inspectInput);

        var page = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(top, Dock.Top);
        page.Children.Add(top);
        page.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _inspectResult });
        return page;
    }

    private void ShowInspected()
    {
        _inspectResult.Children.Clear();
        if (string.IsNullOrWhiteSpace(_inspectInput.Text))
            return;

        var readings = IdInspector.Inspect(_inspectInput.Text);
        if (readings.Count == 0)
        {
            _inspectResult.Children.Add(Text("This doesn't look like any of the IDs Noted knows.", ThemeBrushes.IndianRed));
            return;
        }

        if (readings.Count > 1)
            _inspectResult.Children.Add(Text("This can be read in more than one way:", margin: new Thickness(0, 0, 0, 8)));
        foreach (var reading in readings)
        {
            var content = new StackPanel();
            content.Children.Add(new TextBlock
            {
                Text = reading.Title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });
            // Both ObjectId layouts have the same note, so it is only shown after the last one.
            var repeated = !ReferenceEquals(reading, readings[^1]) && reading.Note == readings[^1].Note;
            content.Children.Add(BuildReading(repeated ? reading with { Note = "" } : reading));
            _inspectResult.Children.Add(new Border
            {
                BorderBrush = ThemeBrushes.LightGray, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
                Padding = new Thickness(12, 8, 12, 10), Margin = new Thickness(0, 0, 0, 10), Child = content
            });
        }

        var id = readings[0].Id;
        var formats = IdKinds.Formats(id.Family);
        if (formats.Count < 2)
            return;
        _inspectResult.Children.Add(Heading("Also written as"));
        var table = MakeTable(GridLength.Auto, new GridLength(1, GridUnitType.Star));
        foreach (var format in formats)
        {
            AddRow(table, Text(format.Name, ThemeBrushes.DimGray, new Thickness(0, 2, 20, 2)), new TextBox
            {
                Text = format.Write(id), FontFamily = Mono, IsReadOnly = true, BorderThickness = new Thickness(0),
                Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center
            });
        }
        _inspectResult.Children.Add(table);
    }

    // ---- Compare ----

    private static UIElement BuildCompare()
    {
        var page = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        var table = MakeTable(GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star));
        AddRow(table, new[] { "Kind", "Size", "Sorts by time", "Shows when it was made", "Best for" }.Select(text =>
        {
            var cell = Cell(text);
            cell.FontWeight = FontWeights.SemiBold;
            return (UIElement)cell;
        }).ToArray());
        var row = 0;
        foreach (var info in IdKinds.All)
        {
            if (row++ % 2 == 0)
            {
                var stripe = new Border { Background = ThemeBrushes.WhiteSmoke };
                Grid.SetRow(stripe, table.RowDefinitions.Count);
                Grid.SetColumnSpan(stripe, table.ColumnDefinitions.Count);
                table.Children.Add(stripe);
            }
            var name = NameWithTag(info, info.FullName);
            name.Margin = new Thickness(6, 4, 14, 4);
            AddRow(table, name, Cell(info.Size), Cell(info.Sorts), Cell(info.ShowsTime), Cell(info.BestFor));
        }
        page.Children.Add(table);

        page.Children.Add(Heading("What the tags mean"));
        page.Children.Add(Text("They say how well a kind suits IDs for sensitive data, not how good it is in general. Always check who is allowed to see the data too. "
            + "A NanoID gets another tag by its title if you make it too short.",
            margin: new Thickness(0, 0, 0, 4)));
        var tags = MakeTable(GridLength.Auto, new GridLength(1, GridUnitType.Star));
        foreach (var tag in IdKinds.Tags)
        {
            var label = MakeTag(tag);
            label.Margin = new Thickness(0, 3, 12, 3);
            label.HorizontalAlignment = HorizontalAlignment.Left;
            AddRow(tags, label, Text(tag.Meaning, margin: new Thickness(0, 3, 0, 3)));
        }
        page.Children.Add(tags);

        page.Children.Add(Heading("The two MongoDB ObjectIds"));
        page.Children.Add(Text("Both are 12 bytes with the time first and a counter last. Only the 5 bytes in the middle differ. "
            + "MongoDB changed them because the drivers did it in different ways, and because some computers don't allow the MD5 hash that some drivers used. "
            + "It also helps when cloned computers have the same name, or containers the same process ID. "
            + "Old and new ones work side by side in the same collection.", margin: new Thickness(0, 0, 0, 10)));
        page.Children.Add(BuildObjectIdHistory());
        page.Children.Add(Text("Here is the same ID read both ways:", margin: new Thickness(0, 10, 0, 4)));
        var sample = IdInspector.Inspect("69d59a80a1b2c31f9000002a");
        foreach (var reading in sample)
        {
            page.Children.Add(Text(reading.Title, margin: new Thickness(0, 4, 0, 4), bold: true));
            page.Children.Add(BuildReading(reading with { Note = "", Created = null }));
        }
        page.Children.Add(Heading(IdKinds.Year2106Title));
        page.Children.Add(Text(IdKinds.Year2106Text));

        page.Children.Add(Heading("Common traps"));
        foreach (var (title, text) in IdKinds.Traps)
        {
            page.Children.Add(Text(title, margin: new Thickness(0, 4, 0, 0), bold: true));
            page.Children.Add(Text(text, margin: new Thickness(0, 0, 0, 6)));
        }
        return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(8), Content = page };

        static TextBlock Cell(string text) => Text(text, margin: new Thickness(6, 4, 14, 4));
    }

    // ---- Shared pieces ----

    private static StackPanel NameWithTag(IdKindInfo info, string name)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
        foreach (var tag in IdKinds.TagsOf(info.Kind))
            panel.Children.Add(MakeTag(tag));
        return panel;
    }

    private static Border MakeTag(IdTag tag)
    {
        var (text, back) = tag.Color switch
        {
            IdTagColor.Green => (ThemeBrushes.Rgb(20, 105, 50), ThemeBrushes.Rgb(208, 240, 216)),
            IdTagColor.Blue => (ThemeBrushes.Rgb(20, 80, 150), ThemeBrushes.Rgb(214, 231, 252)),
            IdTagColor.Orange => (ThemeBrushes.Rgb(150, 70, 0), ThemeBrushes.Rgb(255, 224, 185)),
            _ => (ThemeBrushes.Rgb(165, 25, 35), ThemeBrushes.Rgb(255, 212, 212))
        };
        return new Border
        {
            Background = back, CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 0, 7, 1), Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, ToolTip = tag.Meaning,
            Child = new TextBlock { Text = tag.Text, Foreground = text, FontSize = 11, FontWeight = FontWeights.SemiBold }
        };
    }

    private static StackPanel BuildObjectIdHistory()
    {
        var panel = new StackPanel();
        panel.Children.Add(Text(IdKinds.ObjectIdHistoryText, margin: new Thickness(0, 0, 0, 6)));
        var table = MakeTable(GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star));
        AddRow(table, Cell("Made by", true), Cell("Old layout", true), Cell("New layout", true), Cell("The computer part in the old one", true));
        foreach (var (program, old, computerPart, @new) in IdKinds.ObjectIdHistory)
            AddRow(table, Cell(program), Cell(old), Cell(@new), Cell(computerPart));
        panel.Children.Add(table);
        return panel;

        static TextBlock Cell(string text, bool bold = false) => Text(text, margin: new Thickness(0, 2, 16, 2), bold: bold);
    }

    /// <summary>The ID in colors, when it was made, and a table of its parts.</summary>
    private static StackPanel BuildReading(IdReading reading)
    {
        var panel = new StackPanel();
        var line = new TextBlock
        {
            FontFamily = Mono, FontSize = reading.LayoutIsBinary ? 14 : 19, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
        };
        foreach (var segment in reading.Layout)
        {
            if (segment.Part is not { } part)
            {
                line.Inlines.Add(new Run(segment.Text) { Foreground = ThemeBrushes.Gray });
                continue;
            }
            var (text, back) = ColorsOf(part.Role);
            var run = new Run(segment.Text) { Foreground = text, Background = back, ToolTip = Describe(segment, part) };
            ToolTipService.SetInitialShowDelay(run, 150);
            ToolTipService.SetShowDuration(run, 60_000);
            line.Inlines.Add(run);
        }
        panel.Children.Add(line);

        if (reading.Created is { } created)
            panel.Children.Add(Text($"Made {FormatLocal(created)}, your local time", margin: new Thickness(0, 0, 0, 8)));

        var table = MakeTable(GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star));
        foreach (var part in reading.Parts)
        {
            var (text, back) = ColorsOf(part.Role);
            AddRow(table,
                new Border
                {
                    Background = back, CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 2, 12, 2),
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                    Child = new TextBlock { Text = part.Name, Foreground = text }
                },
                Text(part.Bits > 0 ? $"{part.Bits} {(part.Bits == 1 ? "bit" : "bits")}" : "", ThemeBrushes.DimGray, new Thickness(0, 3, 12, 2)),
                Text(part.Value, margin: new Thickness(0, 3, 0, 2)));
        }
        panel.Children.Add(table);

        if (reading.Note.Length > 0)
            panel.Children.Add(Text(reading.Note, ThemeBrushes.DimGray, new Thickness(0, 6, 0, 0)));
        return panel;
    }

    private static TextBlock Describe(IdSegment segment, IdPart part)
    {
        var text = new TextBlock { MaxWidth = 460, TextWrapping = TextWrapping.Wrap };
        text.Inlines.Add(new Run(part.Name) { FontWeight = FontWeights.SemiBold });
        if (part.Bits > 0)
            text.Inlines.Add(new Run($", {part.Bits} {(part.Bits == 1 ? "bit" : "bits")}"));
        text.Inlines.Add(new Run("\n" + part.Value));
        if (segment.Binary.Length > 0)
            text.Inlines.Add(new Run($"\n{segment.Text} in binary:\n{segment.Binary}") { FontFamily = Mono });
        return text;
    }

    private static string FormatLocal(DateTimeOffset time)
    {
        var local = time.LocalDateTime;
        return local.ToString(local.Ticks % TimeSpan.TicksPerSecond == 0 ? "yyyy-MM-dd HH:mm:ss" : "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
    }

    private static (Brush Text, Brush Back) ColorsOf(IdPartRole role) => role switch
    {
        IdPartRole.Time => (ThemeBrushes.Rgb(20, 80, 150), ThemeBrushes.Rgb(218, 234, 255)),
        IdPartRole.Random => (ThemeBrushes.Rgb(20, 105, 50), ThemeBrushes.Rgb(220, 244, 226)),
        IdPartRole.Counter => (ThemeBrushes.Rgb(165, 35, 45), ThemeBrushes.Rgb(255, 224, 224)),
        IdPartRole.Machine => (ThemeBrushes.Rgb(125, 85, 0), ThemeBrushes.Rgb(255, 241, 200)),
        IdPartRole.Process => (ThemeBrushes.Rgb(160, 70, 10), ThemeBrushes.Rgb(255, 227, 205)),
        IdPartRole.Hash => (ThemeBrushes.Rgb(95, 50, 165), ThemeBrushes.Rgb(236, 226, 255)),
        _ => (ThemeBrushes.Rgb(70, 70, 70), ThemeBrushes.Rgb(228, 228, 228))
    };

    private static Grid BuildList(string[] lines, string mark, Brush color)
    {
        var table = MakeTable(new GridLength(18), new GridLength(1, GridUnitType.Star));
        foreach (var line in lines)
        {
            var sign = Text(mark, color, bold: true);
            AddRow(table, sign, Text(line, margin: new Thickness(0, 0, 0, 3)));
        }
        return table;
    }

    private static Grid MakeTable(params GridLength[] columns)
    {
        var table = new Grid();
        foreach (var width in columns)
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        return table;
    }

    private static void AddRow(Grid table, params UIElement[] cells)
    {
        var row = table.RowDefinitions.Count;
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var column = 0; column < cells.Length; column++)
        {
            Grid.SetRow(cells[column], row);
            Grid.SetColumn(cells[column], column);
            table.Children.Add(cells[column]);
        }
    }

    private static TextBlock Heading(string text) => new()
    {
        Text = text, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 5)
    };

    private static TextBlock Text(string text, Brush? color = null, Thickness margin = default, bool bold = false)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = margin };
        if (color != null)
            block.Foreground = color;
        if (bold)
            block.FontWeight = FontWeights.SemiBold;
        return block;
    }

    private static Button MakeButton(string text) => new()
    {
        Content = text, MinWidth = 90, Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(0, 0, 8, 0)
    };

    private static TextBox MakeBox(double width, string text = "") => new()
    {
        Text = text, Width = width, FontFamily = Mono, Padding = new Thickness(2), VerticalAlignment = VerticalAlignment.Center
    };

    private static ComboBox MakeCombo(double width, params string[] items)
    {
        var combo = new ComboBox { Width = width, VerticalAlignment = VerticalAlignment.Center };
        if (items.Length > 0)
        {
            combo.ItemsSource = items;
            combo.SelectedIndex = 0;
        }
        return combo;
    }
}
