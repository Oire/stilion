# Third-party notices

Punctum is licensed under the Apache License 2.0 (see `LICENSE`). It includes the following
third-party components, each under its own license.

## UTF.Unknown

Punctum uses UTF.Unknown 2.8.0 to guess the encoding of a text file that isn't UTF-8.

- Source: https://github.com/CharsetDetector/UTF-unknown
- Authors: Julian Verdurmen, Rustam Sayfutdinov, Rudi Pettazzi, Shy Shalom
- Based on Ude and uchardet, ports of the Mozilla Universal Charset Detector. The Original Code is
  Mozilla Universal charset detector code; the Initial Developer of the Original Code is Netscape
  Communications Corporation.
- License: Mozilla Public License 1.1 (https://www.mozilla.org/MPL/1.1/)

UTF.Unknown is distributed unchanged, compiled into `punctum.exe`. Its source code is available
under the Mozilla Public License 1.1 at the address above.

## GregsEx

Punctum uses GregsEx 0.7.2, through TextMateSharp, to match the regular expressions of TextMate
grammars when it colors code.

- Source: https://github.com/sebastienros/gregsex
- Author: Sébastien Ros
- License: MIT License

GregsEx is distributed unchanged, compiled into `punctum.exe`.

```text
MIT License

Copyright (c) 2026 Sébastien Ros

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### Oniguruma's Unicode tables, in GregsEx

GregsEx contains tables generated from Oniguruma 6.9.10's `unicode_property_data.c`,
`unicode_fold_data.c` and `unicode_egcb_data.c`; no Oniguruma code is included.

- Source: https://github.com/kkos/oniguruma
- License: BSD 2-Clause License

```text
Copyright (c) 2002-2021  K.Kosako  <kkosako0@gmail.com>
All rights reserved.

Redistribution and use in source and binary forms, with or without modification, are permitted
provided that the following conditions are met: 1. Redistributions of source code must retain the
above copyright notice, this list of conditions and the following disclaimer. 2. Redistributions
in binary form must reproduce the above copyright notice, this list of conditions and the following
disclaimer in the documentation and/or other materials provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE AUTHOR AND CONTRIBUTORS ``AS IS'' AND ANY EXPRESS OR IMPLIED
WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE AUTHOR OR CONTRIBUTORS BE LIABLE FOR ANY
DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS
INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN
IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

## TextMate grammars

Punctum carries TextMate grammars for languages `TextMateSharp.Grammars` doesn't bundle, each from
its language's Visual Studio Code extension, to color code. They are in `src/Punctum/Coloring/Grammars`
and embedded in `punctum.exe`, unchanged unless their section says otherwise.

### Kotlin

- Source: https://github.com/fwcd/vscode-kotlin/blob/4a7c1538754828c1d22a8bee8ff3400045b4352a/syntaxes/kotlin.tmLanguage.json
- Commit: `4a7c1538754828c1d22a8bee8ff3400045b4352a` of https://github.com/fwcd/vscode-kotlin
- In Punctum: `kotlin.tmLanguage.json`
- Authors: George Fraser, fwcd
- License: MIT License

```text
The MIT License (MIT)

Copyright (c) 2016 George Fraser
Copyright (c) 2018 fwcd

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

### D

- Source: https://github.com/Pure-D/code-d/blob/a7db7750247fcb7ffa3aead0fc8f6ad6936d55ad/syntaxes/d.json
- Commit: `a7db7750247fcb7ffa3aead0fc8f6ad6936d55ad` of https://github.com/Pure-D/code-d
- In Punctum: `d.tmLanguage.json`
- Authors: Jan Jurzitza (code-d); the grammar comes from Jan Van Uytven's d-struct
  (https://github.com/ysgard/d-struct)
- License: MIT License, for code-d and for the grammar (code-d's `syntaxes/d.yml-LICENSE`)

```text
The MIT License (MIT)

Copyright (c) 2015 Jan Jurzitza

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

```text
Copyright (c) 2014 Jan Van Uytven

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

### Elixir, Embedded Elixir and HTML (Embedded Elixir)

- Sources:
  - https://github.com/elixir-lsp/vscode-elixir-ls/blob/e3590494deed42cb38879ee190539d1a4331ae65/syntaxes/elixir.json
  - https://github.com/elixir-lsp/vscode-elixir-ls/blob/e3590494deed42cb38879ee190539d1a4331ae65/syntaxes/eex.json
  - https://github.com/elixir-lsp/vscode-elixir-ls/blob/e3590494deed42cb38879ee190539d1a4331ae65/syntaxes/html-eex.json
- Commit: `e3590494deed42cb38879ee190539d1a4331ae65` of https://github.com/elixir-lsp/vscode-elixir-ls
- In Punctum: `elixir.tmLanguage.json`, `eex.tmLanguage.json`, `html-eex.tmLanguage.json`
- Authors: The Elixir community
- License: MIT License

```text
MIT License

Copyright (c) 2017-2022 The Elixir community

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### Erlang

- Source: https://github.com/erlang-ls/grammar/blob/49f7a9ab6a69a11e097482a1e885e2321cbb1dd7/Erlang.plist
- Commit: `49f7a9ab6a69a11e097482a1e885e2321cbb1dd7` of https://github.com/erlang-ls/grammar
- In Punctum: `erlang.tmLanguage.json`
- Authors: The Erlang LS contributors; forked from the Erlang TextMate bundle
  (https://github.com/textmate/erlang.tmbundle)
- License: Apache License 2.0, the same text as Punctum's own `LICENSE`

Punctum converted `Erlang.plist`, a property list, to JSON, the form TextMateSharp reads, and
changed nothing else; the file says so in its `information_for_contributors` key.

The Erlang TextMate bundle it was forked from was published with this notice:

```text
Permission to copy, use, modify, sell and distribute this
software is granted. This software is provided "as is" without
express or implied warranty, and with no claim as to its
suitability for any purpose.
```

### Haskell

- Source: https://github.com/JustusAdam/language-haskell/blob/455c8fa1d5cb52198f177a89a2fcb82c2e7f9491/syntaxes/haskell.YAML-tmLanguage
- Commit: `455c8fa1d5cb52198f177a89a2fcb82c2e7f9491` of https://github.com/JustusAdam/language-haskell
- In Punctum: `haskell.tmLanguage.json`
- Authors: Justus Adam and the language-haskell contributors
- License: BSD 3-Clause License

Punctum converted `haskell.YAML-tmLanguage` from YAML to JSON, as the project's own build does, and
changed nothing else; the file says so in its `information_for_contributors` key.

```text
Copyright (c) 2017 Justus Adam

All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

    * Redistributions of source code must retain the above copyright
      notice, this list of conditions and the following disclaimer.

    * Redistributions in binary form must reproduce the above
      copyright notice, this list of conditions and the following
      disclaimer in the documentation and/or other materials provided
      with the distribution.

    * Neither the name of Justus Adam nor the names of other
      contributors may be used to endorse or promote products derived
      from this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

### Nim

- Source: https://github.com/nim-lang/vscode-nim/blob/ebe8b3483970639e5186917e912c4b4c76fafc61/syntaxes/nim.json
- Commit: `ebe8b3483970639e5186917e912c4b4c76fafc61` of https://github.com/nim-lang/vscode-nim
- In Punctum: `nim.tmLanguage.json`
- Authors: Xored Software Inc. and the vscode-nim contributors
- License: MIT License

```text
vscode-nim

The MIT License (MIT)

Copyright (c) Xored Software Inc.

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and
associated documentation files (the "Software"), to deal in the Software without restriction,
including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense,
and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so,
subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial
portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT
NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH
THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

### OCaml and OCaml Interface

- Sources:
  - https://github.com/ocamllabs/vscode-ocaml-platform/blob/a1c4a849fa5d1127e2aaa4f31bc8744aba1c3bc2/syntaxes/ocaml.json
  - https://github.com/ocamllabs/vscode-ocaml-platform/blob/a1c4a849fa5d1127e2aaa4f31bc8744aba1c3bc2/syntaxes/ocaml.interface.json
  - https://github.com/ocamllabs/vscode-ocaml-platform/blob/a1c4a849fa5d1127e2aaa4f31bc8744aba1c3bc2/syntaxes/ocamldoc.json
- Commit: `a1c4a849fa5d1127e2aaa4f31bc8744aba1c3bc2` of https://github.com/ocamllabs/vscode-ocaml-platform
- In Punctum: `ocaml.tmLanguage.json`, `ocaml.interface.tmLanguage.json`, `ocamldoc.tmLanguage.json`
- Authors: OCaml Labs
- License: ISC License

```text
ISC License

Copyright (c) 2019 OCaml Labs

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
```

### Scala

- Source: https://github.com/scala/vscode-scala-syntax/blob/4fef64ae00af924abbe17674cc5f8437dd914b19/syntaxes/Scala.tmLanguage.json
- Commit: `4fef64ae00af924abbe17674cc5f8437dd914b19` of https://github.com/scala/vscode-scala-syntax
- In Punctum: `scala.tmLanguage.json`
- Authors: Nicolas Stucki and the vscode-scala-syntax contributors
- License: MIT License

```text
MIT License

Copyright (c) 2018 Nicolas Stucki

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### TOML

- Source: https://github.com/tamasfe/taplo/blob/08f343be02ce1b20296470396a42f0fa47820449/editors/vscode/toml.tmLanguage.json
- Commit: `08f343be02ce1b20296470396a42f0fa47820449` of https://github.com/tamasfe/taplo
- In Punctum: `toml.tmLanguage.json`
- Authors: Ferenc Tamás and the Taplo contributors
- License: MIT License

```text
MIT License

Copyright (c) 2020 Ferenc Tamás

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### Zig

- Source: https://github.com/ziglang/vscode-zig/blob/38309f0b1dc0c1bdc4b23e78594302bf28ef43d1/syntaxes/zig.tmLanguage.json
- Commit: `38309f0b1dc0c1bdc4b23e78594302bf28ef43d1` of https://github.com/ziglang/vscode-zig
- In Punctum: `zig.tmLanguage.json`
- Authors: Marc Tiehuis and the vscode-zig contributors
- License: MIT License

```text
The MIT License (MIT)

Copyright (c) 2017 Marc Tiehuis

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```
