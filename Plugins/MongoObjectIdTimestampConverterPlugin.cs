using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Noted.Services;

namespace Noted;

public partial class MainWindow
{
    private static bool TryNormalizeMongoObjectId(string? text, out string objectId)
    {
        objectId = string.Empty;
        var raw = (text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        if (raw.StartsWith("ObjectId(", StringComparison.OrdinalIgnoreCase) && raw.EndsWith(")", StringComparison.Ordinal))
        {
            raw = raw["ObjectId(".Length..^1].Trim();
        }

        if ((raw.StartsWith('"') && raw.EndsWith('"')) || (raw.StartsWith('\'') && raw.EndsWith('\'')))
            raw = raw[1..^1].Trim();

        if (raw.Length != 24)
            return false;

        for (var i = 0; i < raw.Length; i++)
        {
            var c = raw[i];
            var isHex = (c >= '0' && c <= '9')
                        || (c >= 'a' && c <= 'f')
                        || (c >= 'A' && c <= 'F');
            if (!isHex)
                return false;
        }

        objectId = raw.ToLowerInvariant();
        return true;
    }

    private static bool TryGetUtcFromObjectId(string objectId, out DateTimeOffset utcDateTime, out long utcTimestamp)
    {
        utcDateTime = default;
        utcTimestamp = 0;

        var hexTimestamp = objectId[..8];
        if (!uint.TryParse(hexTimestamp, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var seconds))
            return false;

        utcTimestamp = seconds;
        utcDateTime = DateTimeOffset.FromUnixTimeSeconds(utcTimestamp);
        return true;
    }

    private static string ToMongoObjectIdWrapped(string objectId) => $"ObjectId(\"{objectId}\")";

    private void ShowMongoObjectIdTimestampConverterDialog()
    {
        var dlg = new Window
        {
            Title = "ObjectId to Timestamp Converter",
            Width = 1020,
            Height = 900,
            MinWidth = 900,
            MinHeight = 600,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this
        };

        var root = new DockPanel { Margin = new Thickness(12) };

        var bottom = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var status = new TextBlock
        {
            Foreground = ThemeBrushes.DimGray,
            Margin = new Thickness(0, 0, 0, 8),
            TextWrapping = TextWrapping.Wrap
        };
        var closeRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var btnClose = new Button
        {
            Content = "Close",
            Width = 90,
            IsCancel = true,
            IsDefault = true
        };
        var btnLoadSample = new Button
        {
            Content = "Load sample ObjectId",
            Margin = new Thickness(0, 0, 8, 0),
            Padding = new Thickness(12, 0, 12, 0),
            MinWidth = 160
        };
        var btnInspect = new Button
        {
            Content = "Open in GUID Generator",
            ToolTip = "Closes this window and explains the ObjectId part by part",
            Margin = new Thickness(0, 0, 8, 0),
            Padding = new Thickness(12, 0, 12, 0)
        };
        closeRow.Children.Add(btnInspect);
        closeRow.Children.Add(btnLoadSample);
        closeRow.Children.Add(btnClose);
        bottom.Children.Add(status);
        bottom.Children.Add(closeRow);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);

        void SetStatus(string message, Brush? brush = null)
        {
            status.Text = message;
            status.Foreground = brush ?? ThemeBrushes.DimGray;
        }

        static TextBlock Label(string text) => new()
        {
            Text = text,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 4)
        };

        static TextBox InputBox() => new()
        {
            FontFamily = new FontFamily("Consolas, Courier New"),
            Margin = new Thickness(0, 0, 0, 8)
        };

        var panel = new StackPanel();

        panel.Children.Add(new TextBlock
        {
            Text = "Change the ObjectId or any of the time fields, and the rest follows. An ObjectId stores whole seconds.",
            Foreground = ThemeBrushes.DimGray,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        });

        panel.Children.Add(Label("ObjectId (24 hex chars)"));
        var txtObjectIdRaw = InputBox();
        panel.Children.Add(txtObjectIdRaw);

        panel.Children.Add(Label("ObjectId wrapper"));
        var txtObjectIdWrapped = InputBox();
        panel.Children.Add(txtObjectIdWrapped);

        var modeRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 8),
            VerticalAlignment = VerticalAlignment.Center
        };
        modeRow.Children.Add(new TextBlock
        {
            Text = "Time mode:",
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        });
        var cmbTimeMode = new ComboBox
        {
            Width = 150
        };
        cmbTimeMode.Items.Add("Local");
        cmbTimeMode.Items.Add("UTC");
        cmbTimeMode.SelectedIndex = 1;
        modeRow.Children.Add(cmbTimeMode);
        panel.Children.Add(modeRow);

        var fieldsGrid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        fieldsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        fieldsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        fieldsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        for (var i = 0; i < 4; i++)
            fieldsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        (TextBlock label, TextBox box) AddField(string labelText, int row, int col)
        {
            var slot = new StackPanel { Margin = new Thickness(0, 0, col < 2 ? 8 : 0, 0) };
            var label = Label(labelText);
            slot.Children.Add(label);
            var box = InputBox();
            slot.Children.Add(box);
            Grid.SetRow(slot, row);
            Grid.SetColumn(slot, col);
            fieldsGrid.Children.Add(slot);
            return (label, box);
        }

        var (lblYear, txtYear) = AddField("Year (Local)", 0, 0);
        var (lblMonth, txtMonth) = AddField("Month (Local)", 0, 1);
        var (lblDay, txtDay) = AddField("Date (Local)", 0, 2);
        var (lblHours, txtHours) = AddField("Hours (Local)", 1, 0);
        var (lblMinutes, txtMinutes) = AddField("Minutes (Local)", 1, 1);
        var (lblSeconds, txtSeconds) = AddField("Seconds (Local)", 1, 2);
        var (_, txtUtcTimestamp) = AddField("UTC Timestamp (Unix seconds)", 2, 0);
        var (_, txtUtcDateTime) = AddField("UTC DateTime (ISO-8601)", 2, 1);

        var spacer = new Border { Height = 0, Margin = new Thickness(0, 0, 0, 8) };
        Grid.SetRow(spacer, 3);
        Grid.SetColumnSpan(spacer, 3);
        fieldsGrid.Children.Add(spacer);

        panel.Children.Add(fieldsGrid);
        panel.Children.Add(Label("How ObjectId is calculated (date -> ObjectId)"));
        var txtCalculationForward = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Consolas, Courier New"),
            MinHeight = 96,
            Margin = new Thickness(0, 0, 0, 8)
        };
        panel.Children.Add(txtCalculationForward);
        panel.Children.Add(Label("How date is calculated from ObjectId (ObjectId -> date)"));
        var txtCalculationReverse = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Consolas, Courier New"),
            MinHeight = 96,
            Margin = new Thickness(0, 0, 0, 8)
        };
        panel.Children.Add(txtCalculationReverse);

        panel.Children.Add(Label("ObjectId byte layout"));
        panel.Children.Add(new TextBlock
        {
            Text = "12 bytes. Newer MongoDB drivers put a random value in the middle, such as the C# driver 2.11 (2020) and the Python driver 3.8 (2019). "
                + "Older drivers put 3 bytes for the computer and the process ID there. The text doesn't show which one was used, and the time is the same in both.",
            Foreground = ThemeBrushes.DimGray,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 6)
        });

        // Each one shows the given ObjectId, or only the names of the parts for null.
        var showLayouts = new List<Action<string?>>();

        void AddLayout(string title, params (string Name, int Bytes, Brush Background)[] parts)
        {
            panel.Children.Add(new TextBlock { Text = title, Margin = new Thickness(0, 0, 0, 2) });
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            var start = 0;
            foreach (var (name, bytes, background) in parts)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(bytes + 1, GridUnitType.Star) });
                var box = new TextBox
                {
                    IsReadOnly = true,
                    FontFamily = new FontFamily("Consolas, Courier New"),
                    Margin = new Thickness(0, 0, start + bytes < 12 ? 8 : 0, 0),
                    Background = background,
                    BorderBrush = ThemeBrushes.Gray
                };
                Grid.SetColumn(box, grid.ColumnDefinitions.Count - 1);
                grid.Children.Add(box);

                var from = start * 2;
                showLayouts.Add(objectId => box.Text = objectId == null
                    ? $"{name} ({bytes} bytes)"
                    : $"{name} ({bytes} bytes): {FormatHexAsBytes(objectId.Substring(from, bytes * 2))}");
                start += bytes;
            }
            panel.Children.Add(grid);
        }

        void ShowLayouts(string? objectId)
        {
            foreach (var show in showLayouts)
                show(objectId);
        }

        var timeColor = ThemeBrushes.Rgb(224, 238, 255);
        var counterColor = ThemeBrushes.Rgb(255, 226, 226);
        AddLayout("New layout", ("time", 4, timeColor), ("random value", 5, ThemeBrushes.Rgb(226, 246, 231)), ("counter", 3, counterColor));
        AddLayout("Old layout", ("time", 4, timeColor), ("machine", 3, ThemeBrushes.Rgb(255, 244, 212)),
            ("process", 2, ThemeBrushes.Rgb(255, 227, 205)), ("counter", 3, counterColor));

        panel.Children.Add(new TextBlock
        {
            Text = "1 byte = 8 bits\n"
                + "1 hex char = 4 bits\n"
                + "1 byte = 2 hex characters\n"
                + "12 bytes x 2 hex chars = 24 characters",
            FontFamily = new FontFamily("Consolas, Courier New"),
            FontSize = 12,
            Foreground = ThemeBrushes.DimGray,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 4)
        });
        panel.Children.Add(Label(IdKinds.Year2106Title));
        panel.Children.Add(new TextBlock
        {
            Text = IdKinds.Year2106Text,
            Foreground = ThemeBrushes.DimGray,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 4)
        });
        root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel });

        const string ForwardFormula = "Math.floor(date.getTime() / 1000).toString(16).padStart(8, \"0\") + rest\n";

        void ClearOutput()
        {
            txtYear.Text = string.Empty;
            txtMonth.Text = string.Empty;
            txtDay.Text = string.Empty;
            txtHours.Text = string.Empty;
            txtMinutes.Text = string.Empty;
            txtSeconds.Text = string.Empty;
            txtUtcTimestamp.Text = string.Empty;
            txtUtcDateTime.Text = string.Empty;
            txtCalculationForward.Text =
                ForwardFormula
                + "The time as 8 hex characters, followed by the other 16 characters of the ObjectId.";
            txtCalculationReverse.Text =
                "new Date(parseInt(objectId.substring(0, 8), 16) * 1000)\n"
                + "Extracts first 8 hex chars, converts to seconds, then to JS Date.";
            ShowLayouts(null);
        }

        var isUpdating = false;
        var hasError = false;
        // The last valid ObjectId. Empty until there is one, or when the field has been cleared.
        var lastObjectId = string.Empty;

        bool UseUtcDateParts() => string.Equals(cmbTimeMode.SelectedItem?.ToString(), "UTC", StringComparison.OrdinalIgnoreCase);

        void UpdateDatePartLabels()
        {
            var modeText = UseUtcDateParts() ? "UTC" : "Local";
            lblYear.Text = $"Year ({modeText})";
            lblMonth.Text = $"Month ({modeText})";
            lblDay.Text = $"Date ({modeText})";
            lblHours.Text = $"Hours ({modeText})";
            lblMinutes.Text = $"Minutes ({modeText})";
            lblSeconds.Text = $"Seconds ({modeText})";
        }

        static bool TryParseNumber(string? text, int min, int max, out int value)
        {
            value = 0;
            if (!int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                return false;
            if (parsed < min || parsed > max)
                return false;
            value = parsed;
            return true;
        }

        static bool TryParseUtcIsoDateTime(string? text, out DateTimeOffset utc)
        {
            var raw = (text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(raw))
            {
                utc = default;
                return false;
            }

            var formats = new[]
            {
                "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
                "yyyy-MM-dd'T'HH:mm:ss'Z'",
                "yyyy-MM-dd'T'HH:mm:ss.fffK",
                "yyyy-MM-dd'T'HH:mm:ssK"
            };

            return DateTimeOffset.TryParseExact(
                raw,
                formats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out utc);
        }

        static string FormatHexAsBytes(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex) || (hex.Length % 2) != 0)
                return hex;

            var parts = new string[hex.Length / 2];
            for (var i = 0; i < parts.Length; i++)
                parts[i] = hex.Substring(i * 2, 2);
            return string.Join(" ", parts);
        }

        // Changing the time keeps the rest of the ObjectId.
        string LastSuffix() => lastObjectId.Length > 0 ? lastObjectId[8..] : "0000000000000000";

        // Keeps the cursor where it is, as this also runs while the user types.
        static void SetText(TextBox box, string text)
        {
            if (box.Text == text)
                return;
            var caret = box.CaretIndex;
            box.Text = text;
            box.CaretIndex = Math.Min(caret, text.Length);
        }

        void UpdateCalculationDetails(DateTimeOffset utc, long unixTimestamp, string objectId, string suffix)
        {
            var prefix = objectId[..8];
            var derivedDate = DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(prefix, 16)).UtcDateTime;
            txtCalculationForward.Text =
                ForwardFormula
                + $"date (UTC): {utc.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffZ}\n"
                + $"Math.floor(date.getTime() / 1000): {unixTimestamp} // seconds since 1970\n"
                + $"toString(16).padStart(8, \"0\"): {prefix}\n"
                + $"rest: {suffix} // the last 16 characters of this ObjectId\n"
                + $"ObjectId: {objectId}\n"
                + "With 16 zeros as the rest, you get the lowest ObjectId for that second. Use it to find everything after a date.";
            txtCalculationReverse.Text =
                "new Date(parseInt(objectId.substring(0, 8), 16) * 1000)\n"
                + $"ObjectId first 8 hex chars: {prefix}\n"
                + $"parseInt(\"{prefix}\", 16): {Convert.ToInt64(prefix, 16)} // set base to 16 (not 10) to interpret string as hexadecimal\n"
                + $"Date result (UTC): {derivedDate:yyyy-MM-ddTHH:mm:ss.fffZ}";

            ShowLayouts(objectId);
        }

        // The field the user types in is left alone until they leave it.
        void PopulateFromUtc(DateTimeOffset time, string suffix, TextBox? typingIn = null)
        {
            var unixTimestamp = time.ToUnixTimeSeconds();
            if (unixTimestamp < 0 || unixTimestamp > uint.MaxValue)
            {
                ShowTimeError("The time must be between 1970 and February 2106, where unsigned 32-bit time ends.");
                return;
            }

            // An ObjectId has no parts of a second.
            var utc = DateTimeOffset.FromUnixTimeSeconds(unixTimestamp);
            var objectId = $"{((uint)unixTimestamp):x8}{suffix}";
            var dateParts = UseUtcDateParts() ? utc : utc.ToLocalTime();
            lastObjectId = objectId;
            hasError = false;

            void Show(TextBox box, string text)
            {
                if (box != typingIn)
                    SetText(box, text);
            }

            Show(txtObjectIdRaw, objectId);
            Show(txtObjectIdWrapped, ToMongoObjectIdWrapped(objectId));
            Show(txtYear, dateParts.Year.ToString(CultureInfo.InvariantCulture));
            Show(txtMonth, dateParts.Month.ToString("00", CultureInfo.InvariantCulture));
            Show(txtDay, dateParts.Day.ToString("00", CultureInfo.InvariantCulture));
            Show(txtHours, dateParts.Hour.ToString("00", CultureInfo.InvariantCulture));
            Show(txtMinutes, dateParts.Minute.ToString("00", CultureInfo.InvariantCulture));
            Show(txtSeconds, dateParts.Second.ToString("00", CultureInfo.InvariantCulture));
            Show(txtUtcTimestamp, unixTimestamp.ToString(CultureInfo.InvariantCulture));
            Show(txtUtcDateTime, utc.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
            UpdateCalculationDetails(utc, unixTimestamp, objectId, suffix);
            SetStatus("All fields show the same time.");
        }

        // The ObjectId keeps the last valid time.
        void ShowTimeError(string message)
        {
            hasError = true;
            SetStatus(lastObjectId.Length > 0 ? message + " The ObjectId still has the last valid time." : message, ThemeBrushes.IndianRed);
        }

        void ConvertFromObjectIdInput(string inputText, bool sourceIsRaw)
        {
            if (isUpdating)
                return;

            isUpdating = true;
            try
            {
                var sourceTrimmed = (inputText ?? string.Empty).Trim();
                var other = sourceIsRaw ? txtObjectIdWrapped : txtObjectIdRaw;
                if (string.IsNullOrWhiteSpace(sourceTrimmed))
                {
                    other.Text = string.Empty;
                    lastObjectId = string.Empty;
                    hasError = true;
                    ClearOutput();
                    SetStatus("Paste a MongoDB ObjectId value.");
                    return;
                }

                if (!TryNormalizeMongoObjectId(sourceTrimmed, out var objectId)
                    || !TryGetUtcFromObjectId(objectId, out _, out var unixTimestamp))
                {
                    other.Text = string.Empty;
                    hasError = true;
                    ClearOutput();
                    SetStatus("Invalid ObjectId. Use 24 hex characters or ObjectId(\"...\").", ThemeBrushes.IndianRed);
                    return;
                }

                var suffix = objectId[8..];
                PopulateFromUtc(DateTimeOffset.FromUnixTimeSeconds(unixTimestamp), suffix);
            }
            finally
            {
                isUpdating = false;
            }
        }

        void ConvertFromDatePartFields(TextBox typingIn)
        {
            if (isUpdating)
                return;

            isUpdating = true;
            try
            {
                if (!TryParseNumber(txtYear.Text, 1970, 2106, out var year)
                    || !TryParseNumber(txtMonth.Text, 1, 12, out var month)
                    || !TryParseNumber(txtDay.Text, 1, 31, out var day)
                    || !TryParseNumber(txtHours.Text, 0, 23, out var hour)
                    || !TryParseNumber(txtMinutes.Text, 0, 59, out var minute)
                    || !TryParseNumber(txtSeconds.Text, 0, 59, out var second))
                {
                    ShowTimeError("Enter a year from 1970 to 2106, and a valid month, date and time.");
                    return;
                }

                if (day > DateTime.DaysInMonth(year, month))
                {
                    ShowTimeError($"{year}-{month:00} has only {DateTime.DaysInMonth(year, month)} days.");
                    return;
                }

                var dateTime = new DateTime(year, month, day, hour, minute, second);
                if (UseUtcDateParts())
                {
                    PopulateFromUtc(new DateTimeOffset(dateTime, TimeSpan.Zero), LastSuffix(), typingIn);
                    return;
                }

                var zone = TimeZoneInfo.Local;
                if (zone.IsInvalidTime(dateTime))
                {
                    ShowTimeError("This local time doesn't exist, as the clock is moved forward then.");
                    return;
                }

                // The hour that comes twice when the clock is moved back: stay in the one that was shown.
                var offset = zone.GetUtcOffset(dateTime);
                if (zone.IsAmbiguousTime(dateTime) && lastObjectId.Length > 0
                    && TryGetUtcFromObjectId(lastObjectId, out var lastUtc, out _)
                    && zone.GetAmbiguousTimeOffsets(dateTime).Contains(zone.GetUtcOffset(lastUtc)))
                {
                    offset = zone.GetUtcOffset(lastUtc);
                }
                PopulateFromUtc(new DateTimeOffset(dateTime, offset).ToUniversalTime(), LastSuffix(), typingIn);
            }
            finally
            {
                isUpdating = false;
            }
        }

        void RefreshDisplayedFromCurrentState()
        {
            // With an invalid ObjectId in the field there is nothing to show yet.
            if (!TryNormalizeMongoObjectId(txtObjectIdRaw.Text, out _)
                || lastObjectId.Length == 0
                || !TryGetUtcFromObjectId(lastObjectId, out var utc, out _))
            {
                return;
            }

            isUpdating = true;
            try
            {
                PopulateFromUtc(utc, LastSuffix());
            }
            finally
            {
                isUpdating = false;
            }
        }

        void ConvertFromUtcTimestampField()
        {
            if (isUpdating)
                return;

            isUpdating = true;
            try
            {
                if (!long.TryParse((txtUtcTimestamp.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var unixTimestamp))
                {
                    ShowTimeError("The UTC timestamp must be a whole number of seconds.");
                    return;
                }

                DateTimeOffset utc;
                try
                {
                    utc = DateTimeOffset.FromUnixTimeSeconds(unixTimestamp);
                }
                catch
                {
                    ShowTimeError("The time must be between 1970 and February 2106, where unsigned 32-bit time ends.");
                    return;
                }

                PopulateFromUtc(utc, LastSuffix(), txtUtcTimestamp);
            }
            finally
            {
                isUpdating = false;
            }
        }

        void ConvertFromUtcDateTimeField()
        {
            if (isUpdating)
                return;

            isUpdating = true;
            try
            {
                if (!TryParseUtcIsoDateTime(txtUtcDateTime.Text, out var utc))
                {
                    ShowTimeError("The UTC DateTime must look like 2027-01-31T14:30:00Z.");
                    return;
                }

                PopulateFromUtc(utc, LastSuffix(), txtUtcDateTime);
            }
            finally
            {
                isUpdating = false;
            }
        }

        void WireCommitHandlers(TextBox box, Action<TextBox> onTyped)
        {
            box.TextChanged += (_, _) => onTyped(box);
            box.LostFocus += (_, _) => TidyUp();
            box.KeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter)
                {
                    e.Handled = true;
                    TidyUp();
                }
            };
        }

        // Writes "5" as "05" and so on. Something invalid is left for the user to correct.
        void TidyUp()
        {
            if (!hasError && !isUpdating)
                RefreshDisplayedFromCurrentState();
        }

        txtObjectIdRaw.TextChanged += (_, _) => ConvertFromObjectIdInput(txtObjectIdRaw.Text, sourceIsRaw: true);
        txtObjectIdWrapped.TextChanged += (_, _) => ConvertFromObjectIdInput(txtObjectIdWrapped.Text, sourceIsRaw: false);
        WireCommitHandlers(txtYear, ConvertFromDatePartFields);
        WireCommitHandlers(txtMonth, ConvertFromDatePartFields);
        WireCommitHandlers(txtDay, ConvertFromDatePartFields);
        WireCommitHandlers(txtHours, ConvertFromDatePartFields);
        WireCommitHandlers(txtMinutes, ConvertFromDatePartFields);
        WireCommitHandlers(txtSeconds, ConvertFromDatePartFields);
        WireCommitHandlers(txtUtcTimestamp, _ => ConvertFromUtcTimestampField());
        WireCommitHandlers(txtUtcDateTime, _ => ConvertFromUtcDateTimeField());
        cmbTimeMode.SelectionChanged += (_, _) =>
        {
            if (isUpdating)
                return;
            UpdateDatePartLabels();
            RefreshDisplayedFromCurrentState();
        };
        btnLoadSample.Click += (_, _) =>
        {
            txtObjectIdRaw.Text = "6613f8a5a9d4c8b72f6e3402";
            SetStatus("Sample ObjectId loaded.");
        };
        btnClose.Click += (_, _) => dlg.Close();
        // Other windows can't be used while this one is open, so it is closed first.
        string? inspectAfterClose = null;
        btnInspect.Click += (_, _) =>
        {
            if (!TryNormalizeMongoObjectId(txtObjectIdRaw.Text, out var objectId))
            {
                SetStatus("Enter a valid ObjectId first.", ThemeBrushes.IndianRed);
                return;
            }
            inspectAfterClose = objectId;
            dlg.Close();
        };

        // Initial sample from request.
        UpdateDatePartLabels();
        txtObjectIdRaw.Text = "69d59a800000000000000000";

        dlg.Content = root;
        dlg.ShowDialog();
        if (inspectAfterClose != null)
            ShowGuidGenerator(inspectAfterClose);
    }
}
