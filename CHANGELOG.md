# Changelog

## 0.99.0 (alpha)

### Saving and restoring

- If the last saved file is damaged, Noted opens the newest one that can be read and tells you. A crash or power cut can no longer leave half a file.
- Deleted pages and sections in long-term notes and documentation can be restored: right-click in the list and choose Restore Deleted.
- Saving no longer moves the cursor, clears the selection or forgets what can be undone, and the cloud copy runs in the background so you can keep typing.
- The cloud copy includes long-term notes, documentation, closed tabs, standup notes and the editable drawings.
- Long-term notes, documentation and images follow along when you change the backup folder. The old folder is left as it is.
- Starting Noted when it is already running shows the open window.
- Closing a tab with unsaved changes suggests keeping it open.
- The log file (noted.log) says when Noted was closed, when it crashed and why, and if the last run ended unexpectedly.

### Look, menus and settings

- Dark theme, chosen in Settings > Colors. The drawing windows stay light.
- Source Code Pro is included and is the default font. Your own font settings are kept.
- Tidier menus with clearer names. Task Panel is now in the View menu, and About is under Help.
- Find (Ctrl+F) can search the current tab, all tabs, or all three workspaces at once, and shows which workspace each match is in. Ctrl+E changes between them, and Up and Down go through the results.
- Go To (Ctrl+P) finds tabs, long-term notes, documentation, settings and plugins by name, all at once. Tab goes to the next group, and tabs and pages are shown behind the window while you choose. Esc takes you back.
- Check English spelling with F7, or right-click > Check Spelling. It checks the selected text or the whole page, and only when you ask. Right-clicking a misspelled word also shows suggestions, and you can add words of your own. It works offline and needs English spellchecking in Windows.
- All keyboard shortcuts are listed in Help > Keyboard Shortcuts.
- Settings has a clearer order and plainer text. If a value is wrong, Noted names it and takes you to it.
- Smileys, styled tags and spreadsheets can be turned on and off.
- Point at the status bar to see what Ln, Col, B, S, U and C mean.
- The status bar only shows the number of bullets when the tab has any.
- In new installs the task panel is open, bullet symbols are shown, Fredagsparty is off and long-term notes start with an empty notebook. Fredagsparty is only shown in short-term notes.
- The Edit menu and the shortcuts work on the page you see in long-term notes and documentation.

### Images and drawings in the text

- Create a drawing by right-clicking in the text, and double-click it to edit it.
- Wide images are shown no wider than the line, and can be resized from there.
- Copy an image to the clipboard by right-clicking it.

### Drawings

- Export all drawings in a tab, ready for printed books and e-books. A book frame shows how much room there is on the page.
- New default theme, Diagrams Improved, and a new theme for print, Technical book diagrams. A theme you have already used is kept.
- Databases and actors can be part of a theme, with their own toolbar buttons.
- The Grayscale button (M) shows the drawing in gray. The colors are kept.
- Choose which ends of an arrow have a head (E), and the direction and position of its text.
- Rectangles and domains have more points where arrows can attach, and the closest ones are shown while you draw.
- Better guides for centering and even spacing when you move a shape.
- Ctrl+C and Ctrl+V copy and paste text while you edit text in a drawing.
- Long names of databases and actors, and text on arrows, are no longer cut off.
- Fixes for large drawings and for drawings on long-term and documentation pages.
- Other programs can open and export drawings with [switches to Noted.exe](docs/drawing-switches.md).

### Plugins

- New GUID Generator for UUIDs, MongoDB's old and new ObjectId, ULID, NanoID and Snowflake. It shows what each part of an ID means and compares the kinds, and Inspect explains an ID you paste. Tags show which kinds suit sensitive data.
- The ObjectId converter shows both the old and the new layout. Changing the time no longer loses the rest of the ObjectId, and you can type in the fields without the text changing under the cursor.
- Project Line Counter finds the project type from the folder, and has types for WPF, Next.js and Azure DevOps.
- Project Line Counter shows ignored files and files that were not counted in separate lists, and no longer freezes while counting. Choose which files to count and ignore in its settings.
- JSON Pretty keeps the last 50 in a history, and has a button for sample JSON.
- The Alarms window no longer adds an alarm by itself, and a new alarm starts at the next full hour.
- The MIDI player follows the theme.
- Empty Tags, Tab Sync and Alarms windows say how to get started.
- Cut-off labels and misplaced fields are fixed in Search Files, JWT Decoder, Project Line Counter and Text Splitter.
