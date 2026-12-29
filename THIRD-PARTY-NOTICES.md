# Third-party notices

## Equalizer APO 1.4.2

Copyright (C) 2012, 2013 Jonas Thedering — <https://sourceforge.net/projects/equalizerapo/>
License: GNU General Public License, version 2 or (at your option) any later version. Full text in [LICENSE](LICENSE).

| File here | Derived from |
|---|---|
| `filtro/infraestructura/filtro-windows.cpp` | `EqualizerAPO.cpp`, `ClassFactory.cpp`, `DllMain.cpp` |
| `filtro/dominio/curva.h` | `filters/BiQuad.h`, `filters/BiQuad.cpp` |

Both were modified in December 2026; each file states it in its header.

## AutoEq

<https://github.com/jaakkopasanen/AutoEq>
Used for: `ventana/presentacion/referencias.csv` (smoothed differences calculated from its published results), the "Neutra (Harman)" bands for the ATH-M30x, and the figures behind the factory signatures. The underlying measurements were made by the people credited in the AutoEq repository.

    MIT License

    Copyright (c) 2018-2022 Jaakko Pasanen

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

## Ideas and figures, not code

- M. Vicanek, *Matched Second Order Digital Filters* (2016): the approach behind the treble correction.
- R. Bristow-Johnson, *Audio EQ Cookbook*: filter shapes and Q conventions.
- A. Farina (AES 122): separating distortion from response with an exponential sweep.
- Shure SM58 user guide: approximate values read from its "Typical Frequency Response" chart.
