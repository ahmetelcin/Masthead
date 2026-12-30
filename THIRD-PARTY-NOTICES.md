# Third-party notices

Masthead's source contains no code taken from another project. The packages below aren't in this repository either; they come
from NuGet or the .NET SDK when you build.

## Distributed with the app

| Component | License | Copyright |
|---|---|---|
| [C#/WinRT](https://github.com/microsoft/CsWinRT) (`WinRT.Runtime.dll`) | MIT | Copyright (c) Microsoft Corporation |
| [.NET and WPF](https://github.com/dotnet) | MIT | Copyright (c) .NET Foundation and Contributors |
| [Bouncy Castle for C#](https://github.com/bcgit/bc-csharp) 2.6.2 (`BouncyCastle.Cryptography.dll`) | [Bouncy Castle License](https://www.bouncycastle.org/licence.html) (MIT) | Copyright (c) 2000-2025 The Legion of the Bouncy Castle Inc. (https://www.bouncycastle.org) |
| Windows SDK projection for .NET (`Microsoft.Windows.SDK.NET.dll`) | [Microsoft Windows SDK license](https://aka.ms/WinSDKLicenseURL) | © Microsoft Corporation |
| [Inno Setup](https://jrsoftware.org/isinfo.php) 6.7.3 (the installer and uninstaller) | [Inno Setup License](https://jrsoftware.org/files/is/license.txt) | Copyright (C) 1997-2026 Jordan Russell, portions Martijn Laan |

The Performance plugin also carries two [PawnIO modules](https://github.com/namazso/PawnIO.Modules) 0.2.12 (`IntelMSR`, `AMDFamily17`),
unmodified, under LGPL-2.1; the license is next to them and their source is at that link. If you turn on the processor temperature,
it downloads the official [PawnIO](https://pawnio.eu) setup, which has its own license.

## Used only in tests

| Package | License | Copyright |
|---|---|---|
| [xunit](https://github.com/xunit/xunit) 2.9.3, xunit.runner.visualstudio 3.1.4 | [Apache-2.0](https://licenses.nuget.org/Apache-2.0) | Copyright (C) .NET Foundation |
| [coverlet.collector](https://github.com/coverlet-coverage/coverlet) 6.0.4 | MIT | Copyright (c) 2018 Toni Solarin-Sodara |
| [Microsoft.NET.Test.Sdk](https://github.com/microsoft/vstest) 17.14.1 | MIT | Copyright (c) Microsoft Corporation |
| [Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json) 13.0.3 (comes with the test packages) | MIT | Copyright (c) 2007 James Newton-King |

## MIT license text

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the
Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## Sources of information only

Only protocol facts (device numbers, byte order, addresses, a shortcut) were learned from
[HeadsetControl](https://github.com/Sapd/HeadsetControl) and [G-Helper](https://github.com/seerge/g-helper) (GPL-3.0), and from
[SteelSeries-NET-API](https://github.com/DataNext27/SteelSeries-NET-API) (MIT). Their code wasn't copied or translated.

Weather data comes from [Open-Meteo](https://open-meteo.com) (CC BY 4.0) and lyrics from [LRCLIB](https://lrclib.net).
