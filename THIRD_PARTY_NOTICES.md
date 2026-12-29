# Third-Party Notices

This repository includes pixel-art VFX sprite sheets rendered from the following open-source project.
The upstream source repository is kept outside the Godot build tree (`tools/vendor/pixelfx/`), and **non-MIT font assets (`gallery/fonts/`, including Patch Pixel) are explicitly excluded and NOT copied into `game/`**.

---

## patch-gg/pixelfx

- **Source:** https://github.com/patch-gg/pixelfx
- **Version:** `0.3.1`
- **License:** MIT License
- **Used Assets:** Rendered transparent PNG sprite sheets & metadata under `game/assets/vfx/pixelfx/` (combat slashes, hit sparks, divine shield, dash/gather dust bursts, campfire flame loop, rising smoke, falling leaves, fireflies, arcane portal & rune circle).
- **Excluded Assets:** `gallery/fonts/` (`Patch Pixel` font — excluded from `game/`).

### Upstream `NOTICE.md`

> **Hugo Duprez.** `src/core/sim.js` and the effects that say so at the top of their file adapt Sprite Fusion's open-source pixel art VFX (https://www.spritefusion.com/pixel-art-vfx), Copyright (c) 2026 Hugo Duprez, MIT License.
>
> **Hollow Crown.** `src/core/act.js` adapts how Hollow Crown plays its skills (poses on 12 fps steps, hit-stops, the springy straw target), from https://github.com/rehan-remade/hollow-crown, Copyright (c) 2026 rehan-remade, MIT License.
>
> **Patch Pixel.** The font in `gallery/fonts` is Patch's own and is not covered by this repository's MIT license. (Excluded from Fronteris `game/`.)

### MIT License

```text
MIT License

Copyright (c) 2026 Patch
Copyright (c) 2026 Hugo Duprez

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
