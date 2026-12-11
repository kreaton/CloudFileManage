# Third-party notices

**CloudFileManage** is © 2026 Per Hejndorf and is licensed under the [MIT License](LICENSE), except where stated below. This file lists the third-party components and assets it uses, each under its own licence. Licence texts and copyright notices are kept by the upstream projects at the *Source* links; where a licence requires its notice to travel with binaries, the upstream package already carries it.

_Last reviewed: 2026-12-11. Versions are the ones resolved in this repository at that date; Dependabot keeps them current, so check the project files for the exact version of a given release._

## Libraries included in the application

| Library | Version | Licence | Source | Modified |
|---|---|---|---|---|
| Velopack | 1.3.39-g8d2844f | MIT | [NuGet](https://www.nuget.org/packages/Velopack/1.3.39-g8d2844f) · [source](https://github.com/velopack/velopack) | No |

The app also calls Windows' own Cloud Files API (`cldapi.dll`), shell (`shlwapi.dll`) and `ntdll.dll`, which are part of Windows and not shipped with it.

## Build, test and tooling (not distributed)

Used to build or test only; not part of the shipped application.

| Library | Version | Licence | Source | Modified |
|---|---|---|---|---|
| .NET Desktop Runtime (prerequisite, installed separately; not bundled) | 10.0 | MIT | [dotnet/runtime](https://github.com/dotnet/runtime) | No |
| coverlet.collector | 6.0.4 | MIT | [NuGet](https://www.nuget.org/packages/coverlet.collector/6.0.4) · [source](https://github.com/coverlet-coverage/coverlet) | No |
| Microsoft.NET.Test.Sdk | 17.14.1 | MIT | [NuGet](https://www.nuget.org/packages/Microsoft.NET.Test.Sdk/17.14.1) · [source](https://github.com/microsoft/vstest) | No |
| xunit | 2.9.3 | Apache-2.0 | [NuGet](https://www.nuget.org/packages/xunit/2.9.3) · [source](https://github.com/xunit/xunit) | No |
| xunit.runner.visualstudio | 3.1.4 | Apache-2.0 | [NuGet](https://www.nuget.org/packages/xunit.runner.visualstudio/3.1.4) · [source](https://github.com/xunit/visualstudio.xunit) | No |

## Icons and images

| Asset(s) | Origin | Licence |
|---|---|---|
| `CloudFileManage.Wpf/Assets/CloudFileManage.ico`, `CloudFileManage-256.png` | Drawn in code for this project (`tools/make-icon.ps1`) | MIT (as part of this project) |
| `images/banner.png` | Drawn in code for this project (`tools/make-banner.ps1`); the file names in it are made up | MIT (as part of this project) |
| `CloudFileManage.Wpf/Assets/bmc-button.png` | Buy Me a Coffee's official yellow button from their brand assets, resized by the author to 256 × 72 px; links to the author's own Buy Me a Coffee page | Buy Me a Coffee brand asset, used as they provide it for creators' links; not covered by this project's MIT License |
| Help and About button glyphs | Segoe Fluent Icons / Segoe MDL2 Assets, the icon fonts that come with Windows; not shipped with the app | Microsoft font licence (part of Windows) |

## Trademarks

Microsoft, Windows, OneDrive, .NET and other Microsoft product names are trademarks of the Microsoft group of companies. Dropbox is a trademark of Dropbox, Inc. All other product names, logos and brands mentioned in this repository are the property of their respective owners. They are used only to identify the services and tools this project works with, and their use does not imply endorsement. Buy Me a Coffee and its cup logo are trademarks of Buy Me a Coffee.
