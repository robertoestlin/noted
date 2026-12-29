using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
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
            Height = 840,
            MinWidth = 900,
            MinHeight = 760,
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
            Text = "Edit ObjectId or any date/time field. Values sync both ways, and invalid combinations mark ObjectId as invalid. Note: ObjectId timestamp precision is 1 second.",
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
        var txtLayoutHint = new TextBlock
        {
            Text = "12 bytes total: 4-byte timestamp, 3-byte machine identifier, 2-byte process id, 3-byte counter.",
            Foreground = ThemeBrushes.DimGray,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 6)
        };
        panel.Children.Add(txtLayoutHint);

        var txtObjectIdColored = new TextBlock
        {
            FontFamily = new FontFamily("Consolas, Courier New"),
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 2),
            TextWrapping = TextWrapping.Wrap
        };
        var runTimestamp = new Run("00000000");
        var runMachine = new Run("000000");
        var runProcess = new Run("0000");
        var runCounter = new Run("000000");
        runTimestamp.Foreground = ThemeBrushes.SteelBlue;
        runMachine.Foreground = ThemeBrushes.SeaGreen;
        runProcess.Foreground = ThemeBrushes.DarkGoldenrod;
        runCounter.Foreground = ThemeBrushes.IndianRed;
        txtObjectIdColored.Inlines.Add(runTimestamp);
        txtObjectIdColored.Inlines.Add(new Run(" "));
        txtObjectIdColored.Inlines.Add(runMachine);
        txtObjectIdColored.Inlines.Add(new Run(" "));
        txtObjectIdColored.Inlines.Add(runProcess);
        txtObjectIdColored.Inlines.Add(new Run(" "));
        txtObjectIdColored.Inlines.Add(runCounter);
        panel.Children.Add(txtObjectIdColored);

        var partGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        partGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        partGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        partGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        partGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        partGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        TextBox MakePartBox(Brush background)
        {
            return new TextBox
            {
                IsReadOnly = true,
                FontFamily = new FontFamily("Consolas, Courier New"),
                Margin = new Thickness(0, 0, 8, 0),
                Background = background,
                BorderBrush = ThemeBrushes.Gray
            };
        }

        var txtPartTimestamp = MakePartBox(ThemeBrushes.Rgb(224, 238, 255));
        var txtPartMachine = MakePartBox(ThemeBrushes.Rgb(226, 246, 231));
        var txtPartProcess = MakePartBox(ThemeBrushes.Rgb(255, 244, 212));
        var txtPartCounter = MakePartBox(ThemeBrushes.Rgb(255, 226, 226));
        txtPartCounter.Margin = new Thickness(0);

        Grid.SetColumn(txtPartTimestamp, 0);
        Grid.SetColumn(txtPartMachine, 1);
        Grid.SetColumn(txtPartProcess, 2);
        Grid.SetColumn(txtPartCounter, 3);
        partGrid.Children.Add(txtPartTimestamp);
        partGrid.Children.Add(txtPartMachine);
        partGrid.Children.Add(txtPartProcess);
        partGrid.Children.Add(txtPartCounter);
        panel.Children.Add(partGrid);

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
        root.Children.Add(panel);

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
                "Math.floor(date.getTime() / 1000).toString(16) + \"0000000000000000\"\n"
                + "Creates ObjectId prefix from UTC seconds, then appends suffix.";
            txtCalculationReverse.Text =
                "new Date(parseInt(objectId.substring(0, 8), 16) * 1000)\n"
                + "Extracts first 8 hex chars, converts to seconds, then to JS Date.";
            runTimestamp.Text = "00000000";
            runMachine.Text = "000000";
            runProcess.Text = "0000";
            runCounter.Text = "000000";
            txtPartTimestamp.Text = "timestamp (4 bytes)";
            txtPartMachine.Text = "machine (3 bytes)";
            txtPartProcess.Text = "process (2 bytes)";
            txtPartCounter.Text = "counter (3 bytes)";
        }

        var isUpdating = false;
        const string InvalidObjectIdText = "Invalid ObjectId";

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

        string GetSuffixFromCurrentObjectId()
        {
            if (TryNormalizeMongoObjectId(txtObjectIdRaw.Text, out var currentObjectId))
                return currentObjectId[8..];
            if (TryNormalizeMongoObjectId(txtObjectIdWrapped.Text, out currentObjectId))
                return currentObjectId[8..];
            return "0000000000000000";
        }

        void SetObjectIdInvalid(string message)
        {
            txtObjectIdRaw.Text = InvalidObjectIdText;
            txtObjectIdWrapped.Text = InvalidObjectIdText;
            txtCalculationForward.Text =
                "Math.floor(date.getTime() / 1000).toString(16) + \"0000000000000000\"\n"
                + "Cannot build valid ObjectId from current inputs.";
            txtCalculationReverse.Text =
                "new Date(parseInt(objectId.substring(0, 8), 16) * 1000)\n"
                + "Cannot derive valid date from current ObjectId.";
            SetStatus(message, ThemeBrushes.IndianRed);
        }

        void UpdateCalculationDetails(DateTimeOffset utc, long unixTimestamp, string objectId, string suffix)
        {
            var prefix = objectId[..8];
            var derivedDate = DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(prefix, 16)).UtcDateTime;
            txtCalculationForward.Text =
                "Math.floor(date.getTime() / 1000).toString(16) + \"0000000000000000\"\n"
                + $"date (UTC): {utc.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffZ}\n"
                + $"Math.floor(date.getTime() / 1000): {unixTimestamp} // Unix time (Linux epoch seconds)\n"
                + $"toString(16): {prefix}\n"
                + $"suffix used: {suffix}\n"
                + $"ObjectId: {objectId}";
            txtCalculationReverse.Text =
                "new Date(parseInt(objectId.substring(0, 8), 16) * 1000)\n"
                + $"ObjectId first 8 hex chars: {prefix}\n"
                + $"parseInt(\"{prefix}\", 16): {Convert.ToInt64(prefix, 16)} // set base to 16 (not 10) to interpret string as hexadecimal\n"
                + $"Date result (UTC): {derivedDate:yyyy-MM-ddTHH:mm:ss.fffZ}";

            var machine = objectId.Substring(8, 6);
            var process = objectId.Substring(14, 4);
            var counter = objectId.Substring(18, 6);
            runTimestamp.Text = prefix;
            runMachine.Text = machine;
            runProcess.Text = process;
            runCounter.Text = counter;
            txtPartTimestamp.Text = $"timestamp (4 bytes): {FormatHexAsBytes(prefix)}";
            txtPartMachine.Text = $"machine (3 bytes): {FormatHexAsBytes(machine)}";
            txtPartProcess.Text = $"process id (2 bytes): {FormatHexAsBytes(process)}";
            txtPartCounter.Text = $"counter (3 bytes): {FormatHexAsBytes(counter)}";
        }

        void PopulateFromUtc(DateTimeOffset utc, string suffix)
        {
            var unixTimestamp = utc.ToUnixTimeSeconds();
            if (unixTimestamp < 0 || unixTimestamp > uint.MaxValue)
            {
                SetObjectIdInvalid("Timestamp is outside MongoDB ObjectId range.");
                return;
            }

            var objectId = $"{((uint)unixTimestamp):x8}{suffix}";
            var dateParts = UseUtcDateParts() ? utc : utc.ToLocalTime();

            txtObjectIdRaw.Text = objectId;
            txtObjectIdWrapped.Text = ToMongoObjectIdWrapped(objectId);
            txtYear.Text = dateParts.Year.ToString(CultureInfo.InvariantCulture);
            txtMonth.Text = dateParts.Month.ToString("00", CultureInfo.InvariantCulture);
            txtDay.Text = dateParts.Day.ToString("00", CultureInfo.InvariantCulture);
            txtHours.Text = dateParts.Hour.ToString("00", CultureInfo.InvariantCulture);
            txtMinutes.Text = dateParts.Minute.ToString("00", CultureInfo.InvariantCulture);
            txtSeconds.Text = dateParts.Second.ToString("00", CultureInfo.InvariantCulture);
            txtUtcTimestamp.Text = unixTimestamp.ToString(CultureInfo.InvariantCulture);
            txtUtcDateTime.Text = utc.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            UpdateCalculationDetails(utc, unixTimestamp, objectId, suffix);
            SetStatus("Values synchronized.");
        }

        void ConvertFromObjectIdInput(string inputText, bool sourceIsRaw)
        {
            if (isUpdating)
                return;

            isUpdating = true;
            try
            {
                var sourceTrimmed = (inputText ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(sourceTrimmed))
                {
                    if (sourceIsRaw)
                        txtObjectIdWrapped.Text = string.Empty;
                    else
                        txtObjectIdRaw.Text = string.Empty;
                    ClearOutput();
                    SetStatus("Paste a MongoDB ObjectId value.");
                    return;
                }

                if (!TryNormalizeMongoObjectId(sourceTrimmed, out var objectId))
                {
                    ClearOutput();
                    SetStatus("Invalid ObjectId. Use 24 hex chars or ObjectId(\"24-hex\").", ThemeBrushes.IndianRed);
                    return;
                }

                if (!TryGetUtcFromObjectId(objectId, out _, out var unixTimestamp))
                {
                    ClearOutput();
                    SetStatus("Failed to parse ObjectId timestamp.", ThemeBrushes.IndianRed);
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

        void ConvertFromDatePartFields()
        {
            if (isUpdating)
                return;

            isUpdating = true;
            try
            {
                if (!TryParseNumber(txtYear.Text, 1970, 3000, out var year)
                    || !TryParseNumber(txtMonth.Text, 1, 12, out var month)
                    || !TryParseNumber(txtDay.Text, 1, 31, out var day)
                    || !TryParseNumber(txtHours.Text, 0, 23, out var hour)
                    || !TryParseNumber(txtMinutes.Text, 0, 59, out var minute)
                    || !TryParseNumber(txtSeconds.Text, 0, 59, out var second))
                {
                    SetObjectIdInvalid($"Invalid {(UseUtcDateParts() ? "UTC" : "local")} date/time fields.");
                    return;
                }

                DateTime dateTime;
                try
                {
                    var kind = UseUtcDateParts() ? DateTimeKind.Utc : DateTimeKind.Local;
                    dateTime = new DateTime(year, month, day, hour, minute, second, kind);
                }
                catch
                {
                    SetObjectIdInvalid($"Invalid {(UseUtcDateParts() ? "UTC" : "local")} date/time combination.");
                    return;
                }

                var utc = UseUtcDateParts()
                    ? new DateTimeOffset(dateTime)
                    : new DateTimeOffset(dateTime).ToUniversalTime();
                PopulateFromUtc(utc, GetSuffixFromCurrentObjectId());
            }
            finally
            {
                isUpdating = false;
            }
        }

        void RefreshDisplayedFromCurrentState()
        {
            if (TryNormalizeMongoObjectId(txtObjectIdRaw.Text, out var objectId)
                && TryGetUtcFromObjectId(objectId, out _, out var unixTimestamp))
            {
                isUpdating = true;
                try
                {
                    PopulateFromUtc(DateTimeOffset.FromUnixTimeSeconds(unixTimestamp), objectId[8..]);
                }
                finally
                {
                    isUpdating = false;
                }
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
                    SetObjectIdInvalid("Invalid UTC timestamp value.");
                    return;
                }

                DateTimeOffset utc;
                try
                {
                    utc = DateTimeOffset.FromUnixTimeSeconds(unixTimestamp);
                }
                catch
                {
                    SetObjectIdInvalid("UTC timestamp is outside supported range.");
                    return;
                }

                PopulateFromUtc(utc, GetSuffixFromCurrentObjectId());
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
                    SetObjectIdInvalid("Invalid UTC DateTime. Use format yyyy-MM-ddTHH:mm:ss.fffZ.");
                    return;
                }

                PopulateFromUtc(utc, GetSuffixFromCurrentObjectId());
            }
            finally
            {
                isUpdating = false;
            }
        }

        void WireCommitHandlers(TextBox box, Action onCommit)
        {
            box.TextChanged += (_, _) => onCommit();
            box.LostFocus += (_, _) => onCommit();
            box.KeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter)
                {
                    e.Handled = true;
                    onCommit();
                }
            };
        }

        txtObjectIdRaw.TextChanged += (_, _) => ConvertFromObjectIdInput(txtObjectIdRaw.Text, sourceIsRaw: true);
        txtObjectIdWrapped.TextChanged += (_, _) => ConvertFromObjectIdInput(txtObjectIdWrapped.Text, sourceIsRaw: false);
        WireCommitHandlers(txtYear, ConvertFromDatePartFields);
        WireCommitHandlers(txtMonth, ConvertFromDatePartFields);
        WireCommitHandlers(txtDay, ConvertFromDatePartFields);
        WireCommitHandlers(txtHours, ConvertFromDatePartFields);
        WireCommitHandlers(txtMinutes, ConvertFromDatePartFields);
        WireCommitHandlers(txtSeconds, ConvertFromDatePartFields);
        WireCommitHandlers(txtUtcTimestamp, ConvertFromUtcTimestampField);
        WireCommitHandlers(txtUtcDateTime, ConvertFromUtcDateTimeField);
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

        // Initial sample from request.
        UpdateDatePartLabels();
        txtObjectIdRaw.Text = "69d59a800000000000000000";

        dlg.Content = root;
        dlg.ShowDialog();
    }
}
