# The icon

Part of the repository's conventions: `CLAUDE.md` holds the rules that apply everywhere and the index of
these files.

## What it shows

A dark blue square with rounded corners and a thin light blue edge. Across it lies one almost white stylus, leaning
to the right at 45 degrees: its point is at the lower left, its other end at the upper right. Where the point
touches, in the lower left corner, is one round dot, warm yellow. There is nothing else: no letter, no shadow, no
gradient.

The stylus has three parts. The point is a long, narrow triangle. The shaft is straight and slim. The upper end widens
like a fan and is cut off straight, so it's about two and a half times as wide as the shaft: that is the flat end, and
what tells the stylus from a pencil or a pen.

Stilion is named after *stilus*, the Roman writing tool. Its point wrote in wax, and its flat end smoothed the wax to
write again. A stylus also makes braille by hand, dot by dot: the yellow dot is one.

## Colors

- The square: dark blue, `#12294F`.
- The edge: light blue, `#7FB2EC`.
- The stylus: almost white, `#F7F9FC`.
- The dot: warm yellow, `#FFC933`.

## Contrast

By WCAG's formula, where 3 to 1 is the least a shape needs:

- On the square: the stylus 13.7 to 1, the dot 9.4, the edge 6.5.
- On a white taskbar, the square 14.4 to 1. The edge has only 2.2 there, and isn't needed.
- On a black taskbar, the edge 9.5 to 1. The square has only 1.5 there: it's what the edge is for. On Windows' dark
  taskbar, `#202020`, the edge has 7.4.
- The stylus and the dot are close to each other in brightness, 1.5 to 1. Without color, their shapes tell them apart.

Windows doesn't change an icon's colors in its contrast themes. Their backgrounds are nearly black or nearly white, so
the square or its edge stands out on each.

## Measures of the large drawing

It is 256 units wide and high, and fills the whole picture.

- The edge is 8 units wide. The corners are rounded by 56 units.
- The dot is 60 units across, 30 from the left side and 30 from the bottom.
- The stylus is 178 units long. Its flat end is 72 wide and its shaft 28. The point takes the last 54.

## The sizes

`stilion.ico` has nine: 16, 20, 24, 32, 40, 48, 64, 128 and 256 pixels.

- From 32 pixels on, each is the large drawing, `stilion.svg`, made smaller.
- 16, 20 and 24 pixels have drawings of their own: `stilion-16.svg`, `stilion-20.svg` and `stilion-24.svg`. The picture
  is the same, but the edge is one whole pixel, the shaft is thicker for its length, about two to three pixels, and the
  dot is 4, 5 and 6 pixels across. The point is only a blunt end there.

## Changing it

The drawings are in `src/Stilion/Icon/`, written by hand. After a change, run `./scripts/Build-Icon.ps1`, which makes
`stilion.ico` and `stilion.res` from them, and commit them all. `-PngFolder` also gives each size as a picture. Look at every size, large and
at its real size, on white, black and gray, before committing, and correct this file: it is how people who don't see
the icon know it.

## Where it shows

- **`stilion.exe`** carries it (`ApplicationIcon` in `Stilion.csproj`). From there Windows takes it for File Explorer,
  the Start menu's shortcut, its list of installed apps (`UninstallDisplayIcon`), and "Open with Stilion" (the `Icon`
  values in `installer/stilion.iss`). Windows takes the first icon it finds in a program, and in the published
  `stilion.exe` that would be one of wxWidgets', three colored squares. `stilion.res` puts Stilion's first, until WxKit
  does it itself (trypsynth/wxkit#68).
- **The windows** need it said: `WindowIcon.Give` loads it from the running program for the title bar, the taskbar and
  Alt+Tab. Dialogs show none, as usual in Windows.
- **The installer** and its uninstaller have it from `SetupIconFile`.
- **Windows notifications** show it beside Stilion's name, through the Start menu's shortcut. wxWidgets puts no picture
  in the notification itself.
- **The About box** doesn't show it. An icon given to it would turn Windows' own message box, which screen readers read
  whole, into a dialog of wxWidgets'.

`WindowIconTests` check that the file and the built program have every size and that a window has the icon.
`Test-Publish.ps1` checks that the published program's first icon is this one, and its smoke run that its window has it.
