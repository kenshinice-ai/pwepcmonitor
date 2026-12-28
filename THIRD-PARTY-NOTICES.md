# Third-party notices

## LibreHardwareMonitor — MPL-2.0

PWE PC MONITOR uses `LibreHardwareMonitorLib` 0.9.6 for read-only hardware sensor discovery and sampling.

Project: <https://github.com/LibreHardwareMonitor/LibreHardwareMonitor>

Licence: [licenses/MPL-2.0.txt](licenses/MPL-2.0.txt)

No LibreHardwareMonitor source files are modified in this repository.

LibreHardwareMonitor's Windows GPU backends use the vendor interfaces exposed by
the installed graphics driver: NVIDIA NVAPI, AMD ADL/ADL2 and Intel Graphics
Control Library (IGCL). PWE only consumes the managed library's read-only sensor
surface; it does not redistribute `nvapi64.dll`, `atiadlxx.dll` or
`ControlLib.dll`. Those binaries remain part of their respective driver
installations and are governed by their vendor terms.

## DiskInfoToolkit, RAMSPDToolkit-NDD and BlackSharp.Core — MPL-2.0

LibreHardwareMonitor brings these three libraries along. They read drive and memory-module data. None of them is modified.

| Library | Version | Source |
|---|---|---|
| `DiskInfoToolkit` | 1.1.2 | <https://github.com/Blacktempel/DiskInfoToolkit> |
| `RAMSPDToolkit-NDD` | 1.4.2 | <https://github.com/Blacktempel/RAMSPDToolkit> |
| `BlackSharp.Core` | 1.0.7 | <https://github.com/Blacktempel/BlackSharp> |

Copyright Florian K.

Licence: [licenses/MPL-2.0.txt](licenses/MPL-2.0.txt)

## HidSharp — Apache License 2.0

LibreHardwareMonitor uses `HidSharp` 2.6.4 to talk to USB controllers.

Project: <https://software.seekye.com/hidsharp>

Copyright 2010-2025 James F. Bellinger.

Licence: [licenses/Apache-2.0-HidSharp.txt](licenses/Apache-2.0-HidSharp.txt)

## Mono.Posix.NETStandard — Microsoft

LibreHardwareMonitor brings `Mono.Posix.NETStandard` 1.0.0 along for other systems. Windows never calls it.

© Microsoft Corporation. All rights reserved. The package names its terms at <https://go.microsoft.com/fwlink/?linkid=869050>.

## .NET runtime and Windows Desktop runtime — MIT

The downloads carry their own copy of .NET, so nobody has to install it. The packaging script adds two
files from the exact runtime version to the download: `licenses/dotnet-LICENSE.txt` and
`licenses/dotnet-THIRD-PARTY-NOTICES.txt`.

Copyright (c) .NET Foundation and Contributors.

The Windows interface library (`Microsoft.Windows.SDK.NET`, `WinRT.Runtime`) is redistributed under the
Windows SDK licence, <https://aka.ms/WinSDKLicenseURL>.

## PawnIO — external optional prerequisite

PWE PC MONITOR does not bundle the PawnIO kernel driver or its installer. When a
machine needs the extra hardware-access layer, the app opens the official
installer published at <https://github.com/namazso/PawnIO.Setup/releases> and
the user approves installation in Windows. PawnIO remains a separate optional
component with its own source, binary and licensing terms.

## Inter — SIL Open Font License 1.1

Inter is bundled for interface text and numeric readouts.

Copyright 2016 The Inter Project Authors.

## Playfair Display — SIL Open Font License 1.1

Playfair Display is bundled for the wordmark and brand voice. “Playfair Display” is a Reserved Font Name.

Copyright 2017 The Playfair Display Project Authors.

The full SIL Open Font License 1.1 text is included at [licenses/SIL-OFL-1.1.txt](licenses/SIL-OFL-1.1.txt).
