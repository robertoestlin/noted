using System.Windows;
using ICSharpCode.AvalonEdit;

namespace Noted;

/// <summary>
/// AvalonEdit puts an HTML fragment (with syntax colours, font and background) on the clipboard
/// next to the plain text on copy/cut. Rich targets such as Word, Outlook and Teams prefer it,
/// so pasted text arrives styled. Blocking that format makes copies behave like Notepad.
/// </summary>
internal static class PlainTextClipboard
{
    public static void Attach(TextEditor editor)
        => DataObject.AddSettingDataHandler(editor.TextArea, OnSettingData);

    private static void OnSettingData(object sender, DataObjectSettingDataEventArgs e)
    {
        // Keep text plus AvalonEdit's private markers (full-line / rectangular selection), which
        // other apps ignore and AvalonEdit needs to paste such selections back correctly.
        if (e.Format == DataFormats.Html || e.Format == DataFormats.Rtf)
            e.CancelCommand();
    }
}
