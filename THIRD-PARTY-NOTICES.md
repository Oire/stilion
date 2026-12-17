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
