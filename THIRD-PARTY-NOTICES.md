# Third-party notices

DuoListen's own source code is licensed under the [PolyForm Noncommercial License 1.0.0](LICENSE.md).
It includes or bundles the following third-party components, which remain under their own licenses.

| Component | Version | Used for | License |
|---|---|---|---|
| [NAudio](https://github.com/naudio/NAudio) | 2.2.1 | WASAPI capture and playback, resampling | MIT |
| [scrcpy](https://github.com/Genymobile/scrcpy) | 5.1 | Bringing an Android phone's sound over USB (bundled unmodified, with `adb`, SDL and FFmpeg libraries from its Windows release) | Apache License 2.0 (scrcpy); see the `scrcpy\LICENSE.txt` installed next to DuoListen.exe |
| [.NET runtime and WPF](https://github.com/dotnet) | 10 | Bundled runtime (self-contained build) | MIT |

The PolyForm Noncommercial restrictions apply only to DuoListen's own code, not to these components.

---

## NAudio

```
Copyright 2020 Mark Heath

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

```

## scrcpy

```
Copyright (C) 2018 Genymobile
Copyright (C) 2018-2026 Romain Vimont

Licensed under the Apache License, Version 2.0 (the "License");
you may not use this file except in compliance with the License.
You may obtain a copy of the License at

    http://www.apache.org/licenses/LICENSE-2.0

Unless required by applicable law or agreed to in writing, software
distributed under the License is distributed on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
See the License for the specific language governing permissions and
limitations under the License.
```

The scrcpy Windows release also contains `adb` (Android SDK Platform-Tools, Apache License 2.0),
SDL3 (zlib License), FFmpeg libraries (LGPL 2.1+) and libusb (LGPL 2.1+). They are redistributed
unmodified as shipped in the official scrcpy release.
