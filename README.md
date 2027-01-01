# Noted

**Your short-term text workspace.**

## About

Noted is a lightweight tab-based text editor for anything you want to keep for up to about three months.  
It is designed for short- to medium-term information such as tasks, ideas, meeting notes, project context, reference snippets, and todos.  
The app auto-saves all open tabs into timestamped backups, frequently to disk and optionally to a cloud-backed directory if wanted, so your working notes are preserved without manual save steps.  
Notes can be quickly organized with tab rename, close, drag-to-reorder, and per-line highlight support for important details.  
Noted focuses on fast capture and retrieval of active notes, not long-term archival or heavy document management.

## Install

You can install Noted in one of two ways:

1. Build from source code
   - Install the .NET 9 SDK on Windows.
   - Clone this repository and open a terminal in the project folder.
   - Run `dotnet build` to compile, then run `dotnet run` to start the app.

2. Use a prebuilt binary
   - Download the latest Windows `.exe` build provided with the project release.
   - Launch `Noted-<version>.exe` (e.g. `Noted-0.14.0.exe`).

## Drawings from other programs

Other programs can use the drawing window and the export without opening the rest of Noted. Nothing ends up in a tab, and it works while Noted is open.

Edit a drawing. If the file doesn't exist, you start with an empty drawing:

    Noted.exe --edit-drawing C:\models\model.json

Choose the theme for new shapes, and show the drawing in gray:

    Noted.exe --edit-drawing C:\models\model.json --theme "Technical book diagrams" --grayscale

List the themes that `--theme` can use:

    Noted.exe --list-available-drawing-themes

Export one or more drawings without showing a window:

    Noted.exe --export-drawings a.json b.json --to C:\out\print --type svg --color gray --for print --to C:\out\ebook --type png --color color,gray

| Switch | Meaning | Default |
|---|---|---|
| `--to <folder>` | Where to export. Can be repeated, and the switches after it apply to that folder | Beside each drawing |
| `--type` | `svg`, `png` or `svg,png` | `png` |
| `--color` | `color`, `gray` or `color,gray` | `color` |
| `--for` | `print` (600 dpi, thin lines made thicker) or `ebook` (1,800 px wide) | `ebook` |
| `--page 115x160` | Page size in mm. A new drawing then starts with the book frame on | The page size in Settings |
| `--theme "<name>"` | Theme for new shapes, with the name shown in the theme list. Your own themes work too. Only with `--edit-drawing` | The theme used last in Noted |
| `--grayscale` | `on` or `off`. Only `--grayscale` means `on`. Shows the drawing in gray while editing, like the Grayscale button. Only with `--edit-drawing`; exported images follow `--color` | As the drawing was saved |

- Images are named after the drawing: `model.svg`, and `model-gray.svg` in gray. Images with the same name are replaced.
- With `--edit-drawing`, the export switches are optional. When any of them is used, the images are exported at every save.
- `model.json` is always the latest version. Every save is also kept as `versions\model-1.json`, `model-2.json` and so on, which the time machine uses. If another program has changed `model.json`, that content is kept as a version too.
- `--list-available-drawing-themes` is used on its own. Its JSON has `themes`, each with `name`, `builtIn`, and `default`, which is `true` for the theme used when `--theme` is left out.
- The program ends when the window is closed or the export is done, and writes JSON to standard output: `status`, `error` when the switches can't be used, and for each drawing its `file`, `version`, `exported`, `warnings` and `errors`.

| Exit code | Status | Meaning |
|---|---|---|
| 0 | `done` | Saved, exported or listed |
| 1 | `error` | Something failed. Other drawings are still exported |
| 2 | `closed` | The window was closed without saving |
| 3 | `alreadyOpen` | The drawing is already open for editing |

## Development

Noted is a vibe-coded small personal project, built to stay simple, useful, and easy to tweak.
