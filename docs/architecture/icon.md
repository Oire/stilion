# The icon and the logo

Part of the repository's conventions: `CLAUDE.md` holds the rules that apply everywhere and the index of
these files.

## What the icon shows

A bright, medium blue square with generously rounded corners. Across it lies one white stylus, bold and simple,
leaning to the right at 45 degrees: its point is at the lower left, its other end at the upper right. Where the point
touches, in the lower left corner, is one round dot, warm yellow. There is nothing else: no letter, no edge, no
shadow, no gradient.

The stylus has three parts. The point is a sharp triangle. The shaft is straight and thick. The upper end widens
quickly into a short, wide head, cut off straight and with rounded corners, more than twice as wide as the shaft: that
is the flat end, and what tells the stylus from a pencil or a pen.

Stilion is named after *stilus*, the Roman writing tool. Its point wrote in wax, and its flat end smoothed the wax to
write again. A stylus also makes braille by hand, dot by dot: the yellow dot is one.

## What the logo shows

The icon, and centered under it the name, Stilion, a good third wider than the icon. The letters are heavy, with round
ends: Nunito ExtraBold. There are two logos, alike but for the color of the name:

- `stilion-logo` has it in dark navy, for light pages.
- `stilion-logo-on-dark` has it almost white, for dark pages, where navy can't be read.

Around both, everything is transparent.

## The family

Oire's applications each have an icon and a logo, and Stilion's follow them, Ondine's above all: the same blue, yellow,
white and navy, the same corners, the same letters, and in the logo the same sizes and places. Ondine's icon has a
faint gradient and more shapes; Stilion's is plainer.

## Colors

- The square: blue, `#2563EB`.
- The stylus: white, `#FFFFFF`.
- The dot: warm yellow, `#FFC83D`.
- The name: dark navy, `#0E1F45`, or almost white, `#F5F8FF`, on dark pages.

## Contrast

By WCAG's formula, where 3 to 1 is the least a shape needs:

- On the square: the stylus 5.2 to 1, the dot 3.3.
- The square: 5.2 to 1 on a white taskbar, 4.1 on a black one, and 3.15 on Windows' dark one, `#202020`. So the icon
  needs no edge, and a darker blue would need one.
- The stylus and the dot are close to each other in brightness, 1.5 to 1. Without color, their shapes tell them apart.
- The name: navy on white 16 to 1; almost white on `#202020` 15.

Windows doesn't change an icon's colors in its contrast themes. On a dark gray background, such as `#2D3236`, the
square itself has only 2.5 to 1, but the stylus on it is as clear as anywhere.

## Measures of the large drawing

It is 256 units wide and high, and the square fills it.

- The corners are rounded by 60 units.
- The dot is 60 units across, 28 from the left side and 28 from the bottom.
- The stylus is 169 units long. Its flat end is 92 wide and its shaft 40. The point takes the last 55.

`stilion-icon.png` is 2048 pixels wide and high, with a margin of 128 around the square. In the logos, of the same
size, the square is 1008 wide and starts 301 from the top. The name is 1390 wide, and stands 93 under it.

## The sizes

`stilion.ico` has nine: 16, 20, 24, 32, 40, 48, 64, 128 and 256 pixels.

- From 32 pixels on, each is the large drawing, `stilion.svg`, made smaller.
- 16, 20 and 24 pixels have drawings of their own: `stilion-16.svg`, `stilion-20.svg` and `stilion-24.svg`. The picture
  is the same, but the shaft is about two to three pixels thick, and the dot is on whole pixels, 4, 5 and 6 across. The
  point is only a blunt end there.

## Changing them

The drawings are in `src/Stilion/Icon/`, written by hand; only the letters of the name are Nunito's own, turned into
outlines, so nothing needs the font. Its license, the SIL Open Font License 1.1, asks nothing of a picture made with
it, and the font isn't in the repository nor in `stilion.exe`.

After a change, run `./scripts/Build-Icon.ps1`, which makes `stilion.ico`, `stilion.res` and the large PNG files from
the drawings, and commit them all. A change to `stilion.svg` goes into the two logos too. `-PngFolder` also gives each
size as a picture. Look at every size, large and at its real size, on white, black and gray, before committing, and
correct this file: it is how people who don't see the icon know it.

## Where the icon shows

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
- **The README** shows the logo, the one for dark pages to readers whose GitHub is dark. Its alternative text says what
  the picture shows, since GitHub makes a link of it.
- **The About box** doesn't show it. An icon given to it would turn Windows' own message box, which screen readers read
  whole, into a dialog of wxWidgets'.

`WindowIconTests` check that the file and the built program have every size and that a window has the icon.
`Test-Publish.ps1` checks that the published program's first icon is this one, and its smoke run that its window has it.
