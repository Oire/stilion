# Coloring spike results

What the coloring spike (`docs/plans/001-coloring-spike.md`) found: whether the app publishes as
Native AOT, whether TextMateSharp is the tokenizer, and whether RichEdit colored through TOM is
the editor control. Each section is filled in by the task that measures it.

Machine for the numbers below: 12th Gen Intel Core i7-1270P, Windows 11 build 26300, .NET SDK
10.0.405 (the repository's `global.json` asks for the 10.0.4xx band).

## TextMateSharp and Native AOT

### Versions

- `TextMateSharp` 2.0.5 and `TextMateSharp.Grammars` 2.0.5. TextMateSharp 2.0.5 depends on
  `Onigwrap` 1.0.11 for Oniguruma, the regex engine TextMate grammars are written for.
- `StaticLink.libonigwrap` 1.0.11.3, which depends on the same `Onigwrap` 1.0.11 and links its
  static `libonigwrap.lib` into the executable under Native AOT (through `DirectPInvoke` and
  `NativeLibrary` items it adds itself), so no `libonigwrap.dll` ships beside it.
- WxKit 0.2.0-preview.3, which links its wxWidgets libraries statically under Native AOT.
- TextMateSharp 3.0.0-preview.1 wasn't needed, so it wasn't tried. It replaces Onigwrap with
  `GregsEx`, so `StaticLink.libonigwrap` wouldn't apply to it. TextMateSharp 3.0.1 is on nuget.org
  now too; moving to it is a deliberate change for a later phase, not part of this gate.

### Warnings and how each was handled

- With `TrimmerSingleWarn` false, so every trim warning would show on its own line, the Native AOT
  publish gave no trim or AOT warning (`IL....`) and no linker warning (`LNK....`): no C runtime
  mismatch between the static Oniguruma library and WxKit's static libraries. Nothing is
  suppressed.
- One project setting was needed, not a warning but an error: the SDK refuses a Native AOT publish
  of a project that says `SelfContained` false (NETSDK1102, "Optimizing assemblies for size is not
  supported for the selected publish configuration"). The project keeps `SelfContained` false, so
  the framework-dependent test executable can still reference it (NETSDK1151), and sets
  `PublishSelfContained` true, which the SDK applies only to `dotnet publish`.

### Result

- **Native AOT is kept.** `./scripts/Test-Publish.ps1` publishes one `punctum.exe` (plus its
  `.pdb`, which isn't shipped), copies the executable alone into an empty folder, and its `--smoke`
  run exits 0 there.
- The smoke run loads the C# grammar and the Light+ theme from `TextMateSharp.Grammars`, tokenizes
  six lines of C#, and checks the scopes of a `using` directive, the `class` keyword and the class
  name, the line that opens a `/*` comment and the next line still inside it (so the tokenizer
  state carries from line to line), the `string` keyword and a string literal, and that Light+
  colors a comment `#008000`. All pass in the published build, so the embedded grammar and theme
  JSON load and Oniguruma runs under Native AOT.
- **TextMateSharp works**, under the JIT and under Native AOT; coloring stays on TextMate, and
  tree-sitter isn't needed.
- Executable size: 14.1 MB (14,779,392 bytes), WxKit, wxWidgets, Oniguruma and the bundled
  grammars and themes included.
- Startup time to the window, from starting the published executable with no arguments until its
  process has a main window: 196 ms on the first (cold) start, then 61 to 78 ms. The whole `--smoke`
  run (start, grammar and theme load, tokenizing, exit) takes 68 to 75 ms published, against 176 to
  255 ms for the Debug build under the JIT.
