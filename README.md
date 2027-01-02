# Noted

**Notes, drawings and small tools in one Windows app.**

Noted is a tab-based text editor for quick notes, with room for the ones you want to keep. Everything is saved automatically.

## Features

- **Short-term notes:** tabs for tasks, ideas and meeting notes, with bullets, highlighted lines, tags, images, small spreadsheets and lines assigned to people.
- **Long-term notes:** notebooks with sections, pages and sub-pages.
- **Documentation:** packages of pages with text, images and code snippets. Each package is saved as one file.
- **Drawings:** boxes, arrows, databases and more, placed right in the text. Export them as SVG or PNG for books and e-books.
- **Search:** find text in the current tab, all tabs or all three workspaces with Ctrl+F.
- **Spellcheck:** check the English spelling of a page or the selected text with F7. It works offline, and only when you ask.
- **Task panel:** your todo list beside the notes.
- **Tools:** alarms, standup notes, time reports, file search, JSON and JWT tools, DNS lookups, a GUID and password generator, a MIDI player and more in the Plugins menu.
- **Safe notes:** the last 100 saves are kept, closed tabs and deleted pages can be restored, and an extra copy can go to a cloud folder.
- **Light and dark theme.**

Switch between the three kinds of notes with Win+1, Win+2 and Win+3. All shortcuts are listed in Help > Keyboard Shortcuts.

## Install

Noted runs on Windows. Either:

- Download the newest `Noted-<version>.exe` from [`dist/win-x64`](dist/win-x64) and start it. Nothing needs to be installed.
- Or build it yourself: install the .NET 10 SDK, clone this repository and run `dotnet run` in its folder.

## Where your notes are stored

Notes and settings are saved in `c:\tools\backup\noted`. Choose another folder in Settings > Backup, and your notes are copied there.

| In the folder | What it is |
|---|---|
| `noted_<date>_<time>.txt` | All short-term tabs, one file per save |
| `notebooks` | Long-term notes |
| `doc-packages` | Documentation, one `.docp` file per package |
| `images` | Images and drawings |
| `settings.json` and other `.json` files | Settings, todo items, closed tabs and what the plugins save |

- **Extra copy:** choose a cloud storage folder in Settings > Backup, for example one in OneDrive. You can also choose how often it is copied and what is included.
- **New computer:** close Noted and copy the whole folder to the same place on the new computer before you start Noted there. If you have chosen another folder, also copy `c:\tools\backup\noted\settings.json`, which tells Noted where that folder is.

## Drawings from other programs

Other programs can open and export drawings with switches to `Noted.exe`. See [Drawings from other programs](docs/drawing-switches.md).

## Development

Noted is a vibe-coded small personal project, built to stay simple, useful, and easy to tweak.
