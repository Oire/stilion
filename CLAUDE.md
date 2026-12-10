# Punctum — Repo Conventions

Punctum is a light, fast, accessible code editor for Windows, designed with screen reader users
(JAWS, NVDA) in mind and meant to be just as good for sighted users: syntax coloring, a VS Code-like
layout and VS Code themes. .NET 10, Windows x64 only in v1. The interface is built with
[WxKit](https://github.com/trypsynth/wxkit) (.NET bindings to wxWidgets). Apache 2.0.

The roadmap is `docs/plans/000-master-plan.md`: read it first. Each phase has its own plan in
`docs/plans/`; the current one is `docs/plans/001-coloring-spike.md`. A plan's Context and
"Decisions already made" sections are binding; read them before changing anything they cover. The
house conventions follow Oire's other .NET apps, [PlanCake](https://github.com/Oire/plan-cake) and
[SIC!](https://github.com/Oire/sic).

## Accessibility is load-bearing

The primary maintainer is blind and uses JAWS. This is not a "nice to have": it drives every
UI decision. The target is WCAG 2.2 AA, read through WCAG2ICT, with JAWS and NVDA.

- **Labels:** every input control gets a visible `StaticText` label created **immediately
  before** it; WxKit takes a control's accessible name from the `StaticText` created just before
  it. Lists also get `Window.SetAccessibleName`, with the label's words.
- **Keyboard alternatives:** every mouse interaction has a keyboard equivalent. No exceptions.
- **Confirmations close with Escape, meaning No.**
- **Never move focus or the selection without saying so.** Work done in the background, such as
  coloring, must stay silent to screen readers.
- **Messages** announced or shown are short sentences in plain language.
- **Test with a screen reader** before declaring a UI task done; `AccessibilityInfo.Of(window)`
  (role, name and state from MSAA, shipped in the WxKit package) covers what tests can check.

## Localization — WxKit gettext

- Every string the user sees goes through `_()` from the start. Import
  `using static WxKit.Gettext;` and mark strings with `_`, plurals `_n`, context `_p`, both `_pn`.
- The gettext domain is `App.Name` (`Punctum`); the project sets
  `<WxKitTranslationDomain>Punctum</WxKitTranslationDomain>`, because WxKit's default is the
  assembly name, `punctum`.
- Code that doesn't reference WxKit (the tokenizer, change tracking, later the Engine) gets its
  own `_` when it first has a user-visible string.

## Threading

- Every WxKit member must be called on the GUI thread, or it throws.
- `Application.Post(Action)` marshals work onto the GUI thread from any thread; `await` resumes
  there, because `Application.Run` installs a `SynchronizationContext`.

## Layering

- The projects are App (`src/Punctum`) and Tests (`tests/Punctum.Tests`). The Engine and the
  Agent projects come with the phases that need them (see the master plan); don't split into more
  projects for organization's sake.
- The tokenizer and change tracking are plain .NET with no WxKit reference, so the Engine can take
  them later. Only the code that drives the text control touches WxKit.

## Code style

`.editorconfig` is authoritative and `dotnet format Punctum.slnx --verify-no-changes` runs in CI;
run `dotnet format Punctum.slnx` before pushing.

- File-scoped namespaces; namespaces follow folder names under `Oire.Punctum`.
- Opening brace on the same line; `catch` / `else` / `finally` on the same line as the closing
  brace.
- `public class Foo: Bar`: no space before the colon, one after.
- Four-space indent, LF line endings everywhere, 120-column soft limit.
- `TreatWarningsAsErrors` and `MSBuildTreatWarningsAsErrors`, analyzers at `latest`. Suppress
  anything with a targeted `NoWarn` or attribute and a comment explaining why, never by lowering
  the bar globally.
- **One type per file, strictly:** every class, record, interface and enum has its own file
  named after it, nested types included.
- **Naming:** classes that do work end in `-er`/`-or` (`TextChangeTracker`, `TomColorizer`) or in
  `Service`; records and enums are plain nouns. Windows and dialogs are named after what they are
  (`SpikeWindow`). No type is named like its namespace, which C# can't resolve.
- **Constants** live in `Utils/Constants`: `App`, `ExitCode`, and the Win32 messages and values
  (PascalCase, each doc comment giving the Win32 name and the header it comes from).
- `Utils/Constants/App.cs` is named `App`, not `Application`, on purpose: it would shadow
  `WxKit.Application` in every file that imports the namespace. Import it as
  `using App = Oire.Punctum.Utils.Constants.App;`.

## Layout without a designer

- Sizers only, never pixel positions or fixed control sizes. Sizes and spacing come from `FromDip`
  or `ConvertDialogToPixels`, so they scale with the DPI.
- Labels sit before their fields; dialog buttons go in a `StdDialogButtonSizer`.

## Dependencies

- Every package is pinned to an exact version, never floating. Moving one is a deliberate change.
- `WxKit` is pinned to `0.2.0-preview.3`; its positions are `int`.
- `PublishAot` is true: one `punctum.exe` with nothing beside it. `SelfContained` stays false
  because a self-contained app can't be referenced by the framework-dependent test executable
  (NETSDK1151). `PublishSelfContained` is true, because the SDK refuses a Native AOT publish that
  isn't self-contained (NETSDK1102); it applies only to `dotnet publish`.
- `TextMateSharp` and `TextMateSharp.Grammars` are pinned to `2.0.5`, with `StaticLink.libonigwrap`
  `1.0.11.3`, which links Oniguruma into the AOT executable; its `Onigwrap` dependency must match
  TextMateSharp's. `./scripts/Test-Publish.ps1` publishes and runs `--smoke` from an empty folder.

## Error handling at startup

`Program.Main` returns an `ExitCode` and installs handlers for `AppDomain.UnhandledException`
and `TaskScheduler.UnobservedTaskException`: without them, an exception on a background thread
kills the process with no trace. `Application.UnhandledException` (an exception from an event
handler on the GUI thread) is reported and marked `Handled`, so the event loop goes on. Logging
comes in Phase 1; until then these write to `Debug`.

Utility classes report and degrade; they don't show dialogs and don't call `Application.Exit`.
Deciding to stop is `Program`'s job.

## Versioning

GitVersion owns every version number (`GitVersion.yml`). **Never write a `<Version>` literal
into a `.csproj`.** Every version has four parts, `X.Y.Z.N`:

- A three-part tag `vX.Y.Z` (annotated, "Start development of version X.Y.Z") **opens a
  development cycle**. Every commit after it builds as `X.Y.Z.N`, where `N` is the commit
  distance from that tag.
- The release commit gets a **four-part tag `vX.Y.Z.N`** with exactly the version that commit
  builds as. GitVersion doesn't count from a four-part tag; it only marks the commit.
- The next cycle's three-part tag goes on the next commit, never on the release commit itself.

CI checks out with `fetch-depth: 0` because a shallow clone has no tag history. The SDK is pinned
by `global.json` (feature band, `rollForward: latestPatch`); bump it deliberately, since a new band
can bring new analyzer warnings, which are errors here.

## Tests

A single xunit.v3 project, `tests/Punctum.Tests`, with AwesomeAssertions, run on
Microsoft.Testing.Platform (`global.json`), using WxKit's GUI-thread harness.

- Code changes come with tests for the new and changed behavior, success and error paths.
  Interface changes add `AccessibilityInfo` checks for the controls they create.
- A test that can't pass until a later task is written anyway with `Skip = "Until Task N"`.

## Validation

Before a change is done, these pass:

- `dotnet build Punctum.slnx`
- `dotnet test --project tests/Punctum.Tests` (once the test project exists)
- `dotnet format Punctum.slnx --verify-no-changes`

## Public repository

The repository is public. Committed files never name local paths, private repositories or
private tools. Refer to public repositories by their GitHub address.

## Keeping this file short

This file stays under about 40,000 characters. When it grows past that, each area's details move
to `docs/architecture/<area>.md`, and this file keeps a list of those files with one line each.
