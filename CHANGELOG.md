# Changelog

What changes in Stilion for the people who use it. A version has four numbers, such as 1.0.0.250. Nothing is released
yet, so everything is under Unreleased.

## [Unreleased]

This will be Stilion's first version. It is a code editor for Windows that works well with a screen reader, such as
JAWS or NVDA, and just as well by sight.

### Editing

- Open files in tabs, and a folder's files in a tree beside them. Ctrl+Tab goes to the tab you used last, or to the
  next one if you prefer. Ctrl+W or Ctrl+F4 closes one.
- Your code is colored in many languages, among them C#, C++, JavaScript, Python, PHP, Rust, Kotlin and Haskell. You
  can add more from VS Code extensions.
- Find and replace text in the open file, with regular expressions if you like, and go to any line by its number.
- Your screen reader says what Undo and Redo changed.
- Stilion follows `.editorconfig` files. Enter keeps the line's indentation, and Tab and Shift+Tab indent the lines you
  selected, or move them back.
- Files keep their encoding and their line endings, and you can choose others. A file with mixed line endings gets one
  kind, and Stilion tells you.
- Files of up to 120 MB open. For one over 100 MB, Stilion first tells you how long it takes and how much memory it needs.
  When a file takes a while, a progress bar shows how far it has come, which your screen reader reads, and Escape cancels.
- Long lines wrap if you want them to. Line numbers still count the file's own lines.

### Files and folders

- In the tree, create, rename and delete files and folders. What you delete goes to the Recycle Bin, and Stilion asks
  first unless you turn that off. Files that Git ignores aren't shown.
- When another program changes an open file, Stilion loads it again. It asks first if you have unsaved changes in it, and
  tells you if it can't load the file, as when it has grown too large.
- Stilion can save your files by itself, after a delay or when you leave the editor.
- Closing Stilion never makes you decide what to save. Your windows, folders, tabs and unsaved changes are back the next
  time you start it. If it can't keep them, it asks you.

### Finding things

- Search in all the files of a folder with Ctrl+Shift+F, with regular expressions if you like, and only in the files you
  want. The search starts as you type, or only when you press Enter, if you prefer. Results come as they are found, in
  the same order as in the explorer, and a file with very many shows them a thousand at a time. F4 goes from one to the
  next, and Ctrl+C copies the line of one. While a search takes long, you see and hear how many there are so far, and can
  stop it.
- Searches and Ctrl+P leave out the files that `.gitignore` hides, in any folder, as the tree does.
- Open a file by typing a few letters of its name after Ctrl+P. Add a line number, as in `main.cs:12`, to go to that line.
- Find any command by its name with Ctrl+Shift+P.
- Searching uses ripgrep, which the installer includes. If it's missing, Stilion offers to download it, and downloads
  nothing until you say so.

### Appearance and languages

- There are light and dark themes, and Stilion follows Windows' high contrast. It can switch between light and dark
  with Windows, or keep the theme you pick. You can import VS Code's themes.
- The interface is in English, French, German, Russian, Ukrainian and Hebrew, which is laid out from right to left. It
  follows Windows' language, or the one you pick in Settings.

### Keyboard and screen readers

- Everything can be done from the keyboard, and the menus show each command's shortcut. F6 goes from one part of the
  window to the next.
- Notifications are listed in the panel under the editor, which Ctrl+K N opens, so you can come back to one later. While
  you use another program, they come as Windows notifications, unless you turn those off.

### Installing and updating

- The installer sets Stilion up for everyone who uses the computer, or for you alone. Windows' list of installed programs
  shows Stilion's version.
- Right-click a text or code file, or press the Applications key on it, and Open with has Stilion. Installing Stilion
  doesn't change which program opens your files.
- Choose which files Stilion opens in Settings, File Associations, or from the installer's last page. Check a whole kind,
  such as C#, or single types, and type any others. If another program can open them too, Windows asks you once which one
  to use. What you already chose in Windows stays, and a button takes you to Windows' own settings to change it.
- Where Windows lists programs, as in Open with and Task Manager, it's called Stilion Code Editor.
- Type `stilion` in a terminal, with a file or a folder, to open it. `stilion file.cs:12` opens the file at line 12.
- Stilion looks for a new version once a day, unless you turn that off, or when you choose Help, Check for Updates. It
  shows what is new in your language, and installs only what Oire signed. Your tabs and unsaved changes are back
  afterwards.
