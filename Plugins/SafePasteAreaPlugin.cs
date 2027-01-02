using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Noted.Services;

namespace Noted;

/// <summary>Temporary places to paste text and secrets. Nothing in them is ever saved.</summary>
public partial class MainWindow
{
    private const int SafePasteAreaCount = 3;

    /// <summary>Deletes the files from when Safe Paste could save entries. The key was kept beside the data.</summary>
    private static void DeleteOldSafePasteFiles(string folder)
    {
        foreach (var name in new[] { "safe-paste-keys.json", "safe-paste.dat" })
        {
            try { File.Delete(Path.Combine(folder, name)); }
            catch { /* tried again at the next start */ }
        }
    }

    private void ShowSafePasteAreaDialog()
    {
        var dlg = new Window
        {
            Title = "Safe Paste Area",
            Width = 960,
            Height = 800,
            MinWidth = 760,
            MinHeight = 400,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this
        };

        var root = new DockPanel { Margin = new Thickness(12) };

        var infoBox = new Border
        {
            Background = ThemeBrushes.Rgb(238, 247, 255),
            BorderBrush = ThemeBrushes.Rgb(177, 215, 253),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 0, 0, 10),
            Child = new TextBlock
            {
                Text = "Nothing here is saved. Everything is gone when you close this window. "
                    + "Your clipboard is not cleared automatically: use \"Clear clipboard\" when you're done.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = ThemeBrushes.DarkSlateGray
            }
        };
        DockPanel.SetDock(infoBox, Dock.Top);
        root.Children.Add(infoBox);

        var status = new TextBlock
        {
            Foreground = ThemeBrushes.DimGray,
            Margin = new Thickness(0, 0, 0, 8),
            TextWrapping = TextWrapping.Wrap
        };

        void SetStatus(string message, bool isError = false)
        {
            status.Text = message;
            status.Foreground = isError ? ThemeBrushes.IndianRed : ThemeBrushes.DimGray;
        }

        var btnClearClipboard = new Button
        {
            Content = "Clear clipboard",
            Padding = new Thickness(14, 6, 14, 6),
            ToolTip = "Does not clear the Windows clipboard history (Win+V)"
        };
        btnClearClipboard.Click += (_, _) =>
        {
            try
            {
                Clipboard.Clear();
                SetStatus("Clipboard cleared.");
            }
            catch (Exception ex)
            {
                SetStatus($"The clipboard was not cleared: {ex.Message}", isError: true);
            }
        };
        var btnCompare = new Button
        {
            Content = "Compare secrets",
            Padding = new Thickness(14, 6, 14, 6),
            Margin = new Thickness(8, 0, 0, 0)
        };
        btnCompare.Click += (_, _) => ShowSafePasteCompareDialog(dlg);
        // Not the default button: Enter would close the window and lose everything in it.
        var btnClose = new Button
        {
            Content = "Close",
            Width = 90,
            IsCancel = true,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        btnClose.Click += (_, _) => dlg.Close();

        var buttonRow = new DockPanel();
        buttonRow.Children.Add(btnClearClipboard);
        buttonRow.Children.Add(btnCompare);
        buttonRow.Children.Add(btnClose);
        var bottom = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        bottom.Children.Add(status);
        bottom.Children.Add(buttonRow);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);

        var areas = new StackPanel();
        for (var number = 1; number <= SafePasteAreaCount; number++)
        {
            areas.Children.Add(new Border
            {
                BorderBrush = ThemeBrushes.Gainsboro,
                BorderThickness = new Thickness(0, number == 1 ? 0 : 1, 0, 0),
                Padding = new Thickness(0, number == 1 ? 0 : 8, 8, 10),
                Child = BuildSafePasteArea($"Paste area {number}", dlg, SetStatus)
            });
        }
        root.Children.Add(new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = areas
        });

        dlg.Content = root;
        dlg.ShowDialog();
    }

    /// <summary>One named area with a text field and a secret field beside each other.</summary>
    private static UIElement BuildSafePasteArea(string defaultName, Window dlg, Action<string, bool> setStatus)
    {
        var txtName = new TextBox
        {
            Text = defaultName,
            MaxLength = 60,
            MinWidth = 120,
            FontWeight = FontWeights.SemiBold,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Click to change the name"
        };
        var nameBeforeEdit = defaultName;
        void CommitName()
        {
            var name = txtName.Text.Trim();
            txtName.Text = name.Length == 0 ? defaultName : name;
            nameBeforeEdit = txtName.Text;
        }
        string CurrentName() => txtName.Text.Trim() is { Length: > 0 } name ? name : defaultName;

        txtName.GotKeyboardFocus += (_, _) => nameBeforeEdit = txtName.Text;
        txtName.LostKeyboardFocus += (_, _) => CommitName();
        txtName.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                CommitName();
            else if (e.Key == Key.Escape && txtName.Text != nameBeforeEdit)
                txtName.Text = nameBeforeEdit;
            else
                return;
            txtName.SelectAll();
            e.Handled = true;
        };

        var btnRename = new Button
        {
            Content = "✎",
            Width = 24,
            Height = 22,
            Padding = new Thickness(0),
            Margin = new Thickness(4, 0, 0, 0),
            ToolTip = "Change the name"
        };
        btnRename.Click += (_, _) =>
        {
            txtName.Focus();
            txtName.SelectAll();
        };

        var nameRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        nameRow.Children.Add(txtName);
        nameRow.Children.Add(btnRename);

        var fields = new Grid();
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var text = BuildSafePasteField(isSecret: false, CurrentName, dlg, setStatus);
        var secret = BuildSafePasteField(isSecret: true, CurrentName, dlg, setStatus);
        Grid.SetColumn(secret, 2);
        fields.Children.Add(text);
        fields.Children.Add(secret);

        var panel = new StackPanel();
        panel.Children.Add(nameRow);
        panel.Children.Add(fields);
        return panel;
    }

    /// <summary>Text can be typed and starts visible. A secret can only be pasted and starts masked.</summary>
    private static UIElement BuildSafePasteField(
        bool isSecret, Func<string> areaName, Window dlg, Action<string, bool> setStatus)
    {
        var what = isSecret ? "secret" : "text";
        var value = string.Empty;
        var visible = !isSecret;
        var showingValue = false;

        var box = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Height = 76,
            FontFamily = new FontFamily("Consolas, Courier New")
        };
        var btnVisible = new Button
        {
            Width = 28,
            Height = 24,
            Padding = new Thickness(0),
            Margin = new Thickness(8, 0, 0, 0),
            FontFamily = new FontFamily("Segoe UI Emoji"),
            FontSize = 14
        };
        var btnPaste = new Button { Content = $"Paste {what}", Padding = new Thickness(14, 4, 14, 4) };
        var btnCopy = new Button { Content = $"Copy {what}", Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(8, 0, 0, 0) };
        var btnClear = new Button { Content = $"Clear {what}", Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(8, 0, 0, 0) };
        var count = new TextBlock
        {
            Foreground = ThemeBrushes.DimGray,
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var warning = new TextBlock
        {
            Foreground = ThemeBrushes.IndianRed,
            Margin = new Thickness(0, 4, 0, 0),
            TextWrapping = TextWrapping.Wrap
        };

        void UpdateIndicators()
        {
            count.Text = $"Characters: {value.Length}";
            btnCopy.IsEnabled = value.Length > 0;
            btnClear.IsEnabled = value.Length > 0;

            var hasNewLine = value.Any(ch => ch is '\r' or '\n');
            var hasWhitespace = value.Any(ch => char.IsWhiteSpace(ch) && ch is not ('\r' or '\n'));
            warning.Text = (hasWhitespace, hasNewLine) switch
            {
                (true, true) => "Warning: the secret contains whitespace and line breaks.",
                (true, false) => "Warning: the secret contains whitespace.",
                (false, true) => "Warning: the secret contains line breaks.",
                _ => string.Empty
            };
            warning.Visibility = isSecret && warning.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void ShowValue()
        {
            showingValue = true;
            box.Text = visible ? value : new string('*', value.Length);
            showingValue = false;
            box.IsReadOnly = isSecret || !visible;
            btnVisible.Content = visible ? "👁" : "🙈";
            btnVisible.ToolTip = visible ? $"Hide the {what}" : $"Show the {what}";
            UpdateIndicators();
        }

        void Paste()
        {
            try
            {
                if (!Clipboard.ContainsText())
                {
                    setStatus("The clipboard does not contain text.", true);
                    return;
                }
                value = Clipboard.GetText();
            }
            catch (Exception ex)
            {
                setStatus($"The clipboard could not be read: {ex.Message}", true);
                return;
            }
            ShowValue();
            setStatus($"{areaName()}: {what} pasted.", false);
        }

        box.TextChanged += (_, _) =>
        {
            if (showingValue || box.IsReadOnly)
                return;
            value = box.Text;
            UpdateIndicators();
        };
        box.PreviewKeyDown += (_, e) =>
        {
            // A box that can be typed in handles Ctrl+V by itself.
            if (!box.IsReadOnly || e.Key != Key.V || Keyboard.Modifiers != ModifierKeys.Control)
                return;
            Paste();
            e.Handled = true;
        };
        btnVisible.Click += (_, _) =>
        {
            visible = !visible;
            ShowValue();
        };
        btnPaste.Click += (_, _) => Paste();
        btnCopy.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(value);
                setStatus($"{areaName()}: {what} copied. It stays on the clipboard until you clear it.", false);
            }
            catch (Exception ex)
            {
                setStatus($"Copy failed: {ex.Message}", true);
            }
        };
        btnClear.Click += (_, _) =>
        {
            value = string.Empty;
            ShowValue();
            setStatus($"{areaName()}: {what} cleared.", false);
        };

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(btnVisible, Dock.Right);
        header.Children.Add(btnVisible);
        if (isSecret)
        {
            var btnContains = new Button
            {
                Content = "⊂",
                Width = 24,
                Height = 24,
                Padding = new Thickness(0),
                FontWeight = FontWeights.Bold,
                ToolTip = "Check if the secret contains a text"
            };
            btnContains.Click += (_, _) => ShowSafePasteContainsDialog(dlg, areaName(), value);
            DockPanel.SetDock(btnContains, Dock.Right);
            header.Children.Add(btnContains);
        }
        header.Children.Add(new TextBlock
        {
            Text = isSecret ? "Secret (masked)" : "Text",
            VerticalAlignment = VerticalAlignment.Center
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        buttons.Children.Add(btnPaste);
        buttons.Children.Add(btnCopy);
        buttons.Children.Add(btnClear);
        buttons.Children.Add(count);

        var panel = new StackPanel();
        panel.Children.Add(header);
        panel.Children.Add(box);
        panel.Children.Add(buttons);
        panel.Children.Add(warning);
        ShowValue();
        return panel;
    }

    private static void ShowSafePasteContainsDialog(Window owner, string areaName, string secret)
    {
        var input = new TextBox { MinHeight = 28, FontFamily = new FontFamily("Consolas, Courier New") };
        ShowSafePasteCheckDialog(
            owner,
            $"Contains check - {areaName}",
            "Type text to check if it exists in the secret.",
            [input, new TextBlock
            {
                Text = $"Secret length: {secret.Length} characters",
                Foreground = ThemeBrushes.DimGray,
                Margin = new Thickness(0, 6, 0, 0)
            }],
            update => input.TextChanged += (_, _) => update(),
            () =>
            {
                if (secret.Length == 0)
                    return (null, "Paste a secret first.");
                if (input.Text.Length == 0)
                    return (null, "Enter text to check.");
                return secret.Contains(input.Text, StringComparison.Ordinal)
                    ? (true, "The text is contained in the secret.")
                    : (false, "The text is not contained in the secret.");
            });
    }

    private static void ShowSafePasteCompareDialog(Window owner)
    {
        static PasswordBox NewBox() => new()
        {
            MinHeight = 28,
            FontFamily = new FontFamily("Consolas, Courier New"),
            Margin = new Thickness(0, 2, 0, 8)
        };
        var first = NewBox();
        var second = NewBox();
        ShowSafePasteCheckDialog(
            owner,
            "Secret comparison",
            "Paste two secrets to check if they match.",
            [new TextBlock { Text = "Secret 1:" }, first, new TextBlock { Text = "Secret 2:" }, second],
            update =>
            {
                first.PasswordChanged += (_, _) => update();
                second.PasswordChanged += (_, _) => update();
            },
            () =>
            {
                if (first.Password.Length == 0 && second.Password.Length == 0)
                    return (null, "Enter secrets to compare.");
                if (first.Password.Length == 0 || second.Password.Length == 0)
                    return (null, "Enter both secrets to compare.");
                return string.Equals(first.Password, second.Password, StringComparison.Ordinal)
                    ? (true, "The secrets match.")
                    : (false, "The secrets do not match.");
            });
    }

    /// <summary>A small window with input fields and a result that follows what is typed.</summary>
    private static void ShowSafePasteCheckDialog(
        Window owner, string title, string help, UIElement[] inputs,
        Action<Action> whenChanged, Func<(bool? Ok, string Message)> check)
    {
        var window = new Window
        {
            Title = title,
            Width = 460,
            SizeToContent = SizeToContent.Height,
            MinWidth = 430,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner
        };
        var icon = new TextBlock
        {
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            Width = 26,
            VerticalAlignment = VerticalAlignment.Center
        };
        var result = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        var resultRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        resultRow.Children.Add(icon);
        resultRow.Children.Add(result);
        var btnClose = new Button
        {
            Content = "Close",
            IsCancel = true,
            Width = 90,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };

        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock
        {
            Text = help,
            Foreground = ThemeBrushes.DimGray,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        });
        foreach (var input in inputs)
            panel.Children.Add(input);
        panel.Children.Add(resultRow);
        panel.Children.Add(btnClose);

        void Update()
        {
            var (ok, message) = check();
            icon.Text = ok switch { true => "✔", false => "✖", null => "•" };
            icon.Foreground = ok switch
            {
                true => ThemeBrushes.ForestGreen,
                false => ThemeBrushes.IndianRed,
                null => ThemeBrushes.DimGray
            };
            result.Text = message;
        }

        whenChanged(Update);
        Update();
        window.Loaded += (_, _) => inputs.OfType<Control>().First().Focus();
        window.Content = panel;
        window.ShowDialog();
    }
}
