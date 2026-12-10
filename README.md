# Punctum

Punctum is a light, fast, accessible code editor for Windows, designed with screen reader users
(JAWS, NVDA) in mind and meant to be just as good for everyone else: syntax coloring, a VS Code-like
layout and VS Code themes, with every part of it working as well from the keyboard and with a screen
reader. It is in early development and not usable yet; the current work is a spike that proves the
syntax coloring design.

## Building

You need Windows x64 and the .NET SDK named in `global.json`. Then:

```
dotnet build Punctum.slnx
```

Punctum is licensed under the Apache License 2.0; see `LICENSE`.
