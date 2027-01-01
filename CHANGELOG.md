# Changelog

## 0.99.0 (alpha)

- Export all drawings in a tab, ready for printed books and e-books.
- Other programs can open a drawing for editing, and export drawings, with switches to Noted.exe. See README.
- Switches for choosing the theme (`--theme`) and grayscale (`--grayscale`) when another program opens a drawing.
- Switch for listing the drawing themes (`--list-available-drawing-themes`).
- New drawing theme, Technical book diagrams, with sizes for print and few colors that also look different in grayscale.
- Grayscale button in drawings (M) shows the drawing in gray. The colors are kept.
- Databases and actors can be part of a drawing theme, with their own toolbar buttons. Turn them on for your own themes in the theme settings.
- Long database names use more of the cylinder, and long actor names are no longer cut off in the image.
- The last letter of text on arrows no longer disappears.
- Book frame in drawings shows how much room there is on the page.
- Create a drawing by right-clicking in the text. The drawing window opens maximized.
- Double-click a drawing in the text to edit it.
- Wide images are shown no wider than the line, and can be resized from there.
- Copy an image to the clipboard by right-clicking it.
- Dark theme, chosen in Settings > Colors. The drawing windows stay light.
- The MIDI player follows the theme: light in light mode, and its usual dark look in dark mode.
- Source Code Pro is included and is the default font (size 15, medium). Your own font settings are kept.
- Diagrams Improved is the default theme in drawings. A theme you have already used is kept.
- JSON Pretty keeps the last 50 in a history, and has a button for sample JSON.
- Project Line Counter has project types for WPF, Next.js and Azure DevOps, and finds the type from the folder. Choose another type to keep that one.
- Project Line Counter always counts `.env*`, `.sh`, `.yml`, `.yaml` and PowerShell files, and never `.svg`, `.docx`, `.txt`, `.ttf`, `.tsbuildinfo` or `.gitattributes`. Change it under Settings > Always Count and Ignore Files.
- Project Line Counter shows ignored files and files that were not counted in separate lists.
- Project Line Counter skips `node_modules`, `.next` and `.git` in web projects and counts `.mjs`. It never counts `package-lock.json`, and the window no longer freezes while counting.
- The task panel is open by default in new installs. If you have closed it, it stays closed.
- Moving a shape in a drawing shows only the center guide when it is centered on a shape of the same size. An outer guide is also shown when it lines up with a shape that isn't centered.
- Even spacing in drawings also works when arrows or lines run past the gaps between the shapes. All the equal gaps stay marked while the shape sticks.
- Even spacing in drawings also works for a shape between two others: it sticks in the middle, and the gaps on both sides are marked. It also works to the left of and above the others.
- Text on steep arrows is horizontal again. Each arrow has a text direction (Automatic, Follow arrow or Horizontal) and a position in percent along the arrow. The line ends closer to the text on sloped arrows.
- Choose which end of an arrow has the head: none, left, right or both (top or bottom on steep arrows). It works on several arrows at once and can be undone, and the head no longer switches ends by itself. Press E to step through them: the way the arrow was drawn, both ends, the opposite way and none.
- Rectangles and domains have two more points on each side where arrows can attach. The points of the shape closest to the pointer are shown while you draw an arrow or move one of its ends.
- Ctrl+C and Ctrl+V copy and paste text while you edit text in a drawing, also between shapes and other programs.
- New users start with an empty notebook in long-term notes: Main, with the section General and the page First page.
- The Fredagsparty background is only shown in short-term notes, not in long-term notes or documentation.
- Fixes for large drawings and for drawings on long-term and documentation pages.
