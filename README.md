<div align="center">

# 🐳 BatteryPet

**Your peripheral battery, a little company on your desktop.**

Windows pixel tray battery monitor · Interactive desktop pet · Agent-assisted device adapters

[![Release](https://img.shields.io/badge/release-v0.9.1-33ACA1?style=flat-square)](https://github.com/sadwind227/BatteryPet/releases/tag/v0.9.1)
[![Platform](https://img.shields.io/badge/platform-Windows_10%2F11_x64-1B7E6E?style=flat-square)](https://github.com/sadwind227/BatteryPet/releases)
[![Runtime](https://img.shields.io/badge/runtime-.NET_8_Self--Contained-512BD4?style=flat-square)](licenses/dotnet/README.md)
[![License](https://img.shields.io/badge/license-MIT-2EA44F?style=flat-square)](LICENSE)

[简体中文](README.zh-CN.md) · [Download](https://github.com/sadwind227/BatteryPet/releases) · [What's new](CHANGELOG.md) · [User guide](docs/USER_GUIDE.zh-CN.md) · [Hardware](#-hardware-support) · [Adapters](#-device-adapters) · [Build](#-build-and-package)

<br>

<img src="docs/images/pet-themes.png" alt="BatteryPet's three drawn whale themes and touch feedback" width="760">

</div>

---

BatteryPet displays supported peripheral batteries as readable pixel tray icons. Keep it quietly in the tray, or click the desktop pet whenever you want to pop up a temporary battery bubble.

> [!TIP]
> **Ready to run out of the box**: both the EXE installer and the portable ZIP bundle the Microsoft .NET 8 runtime—no separate Python or .NET installation is required.

## ✨ Highlights in v0.9.1

- **Multi-brand 2.4 GHz / USB & Bluetooth support**: experimental HID support for Logitech LIGHTSPEED, Razer Viper Ultimate, ATK, MCHOSE K7 V2 Ultra+, and ROG Omni (17 VID/PID entries + 17 ROG paired child PIDs), alongside BLE Battery Service (`0x180F` / `0x2A19`) and Windows battery reports.
- **5-step guided device adaptation & update checks**: local read-only resource inspection, agent task export, two-point reference verification, and built-in GitHub release checks with SHA-256 verification.
- **v0.9.1 background performance & stability fixes**:
  - Eliminated per-mousemove full repaints when hovering with high-polling-rate (1000Hz+) gaming mice and throttled drag repaints to 16 ms;
  - Stopped the 50 ms animation timer when idle/static, switched the battery bubble to on-demand rendering, and reused `AlphaWindow`'s backing `Bitmap` surface;
  - Cached tray `Icon` instances and reused tray `ContextMenuStrip`s (preventing 60 s background refreshes from closing an open menu), merged scan results in O(N+M), and skipped layout updates while the panel is hidden;
  - Cached verified update installer snapshots to skip redundant ~68 MB SHA-256 re-hashing on background checks;
  - Added bounded 2 s exit/pipe drain on Bluetooth helper timeouts, differentiated HID vs adapter timeout messages, reused `NativeHid` async event/overlapped buffers, and deduplicated interface paths passed to `RogOmni`.

---

## 📦 Get started

**Choose the EXE installer for everyday use or upgrades, the portable ZIP to manage the app folder yourself, or the source ZIP to inspect and modify the code. You do not need all three.**

| File | Intended use | How to use it |
| --- | --- | --- |
| ⭐ **`BatteryPet-v0.9.1-Setup.exe`** | Recommended for most users and upgrades | Enter or browse for an installation location, then launch from the Start menu. Later upgrades remember the selected installation root. |
| `BatteryPet-v0.9.1-windows-x64-preview.zip` | Manual folder management or keeping multiple versions | Extract the entire archive to a writable folder and run `BatteryPet.exe`. No installer is needed. |
| `BatteryPet-v0.9.1-source.zip` | Developers and source inspection | Contains source, build scripts and documentation. Compile it yourself; this is not a ready-to-run application package. |

These filenames describe the locally prepared v0.9.1 build. Check [Releases](https://github.com/sadwind227/BatteryPet/releases) for versions and assets actually published. GitHub's automatic **Source code (zip/tar.gz)** downloads also contain source, not the portable app.

### First launch

1. Use **Windows 10/11 x64** and download **either Setup.exe or windows-x64-preview.zip** from Releases.
2. For the EXE, select an installation location. For the ZIP, extract everything and run `BatteryPet.exe`.
3. Keep every DLL, JSON file and subfolder beside `BatteryPet.exe`; **copying the EXE alone is insufficient**.

<details>
<summary>🔄 Upgrading from an older version (click to expand)</summary>

- **EXE:** exit the old app through its tray menu, then run the new installer. It pre-fills the previous installation root and lets you choose another. Each upgrade uses a new version subfolder and keeps the old program for rollback. Settings, assets, enabled adapters and verification records are backed up first. Existing sign-in startup and the Start menu shortcut are updated to the new executable; disabled startup stays disabled.
- **ZIP:** exit the old app, extract the new version to a new folder and start it. Settings and adapters remain available under the same Windows account. If sign-in startup is enabled, turn it off and on in the new app to update its executable path.

Saved device adapters do not need to be regenerated. See the [installation and upgrade guide (Chinese)](docs/UPGRADE.zh-CN.md) for backup locations, rollback and compatibility limits.

</details>

> [!NOTE]
> The portable ZIP needs no installation, but settings and assets remain in the current account's `%LOCALAPPDATA%\BatteryPet` and do not transfer automatically with the folder. Optional agent-assisted adaptation requires the selected agent to be installed and signed in; normal battery monitoring needs no agent.

---

## 🎯 What it does

| 🔋 Battery monitoring | 🐳 Desktop companion |
| --- | --- |
| Large pixel digits, ring and battery tray styles | Click to show a temporary battery bubble |
| Battery-dependent colors and per-device alert thresholds | Drag within screen boundaries; move across monitors |
| Automatic refresh every **30–3600 seconds**, default 60 | 60–180% size, three colors, animation and always-on-top |
| Click a device tray icon to refresh immediately | Import PNG/JPG/GIF/BMP and optional WAV/MP3 click sounds |
| Retains and marks old values after a failed read | Optional Windows sign-in startup and tray-only silent mode |

Set the refresh interval in **启动与素材 → 电量自动刷新**. Changes take effect immediately and survive a restart. Closing the panel keeps BatteryPet running; quit through its tray menu.

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/images/device-panel-demo.png" alt="Device panel with a labeled simulated reading" width="100%">
      <br><sub><b>Device panel preview</b> (labeled demonstration data)</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/images/settings.png" alt="Startup and refresh settings" width="100%">
      <br><sub><b>Refresh, startup and custom asset settings</b></sub>
    </td>
  </tr>
</table>

---

## 🖱️ Hardware support

| Hardware | Connection | Status |
| --- | --- | --- |
| Logitech G502 X LIGHTSPEED, receiver `046D:C547` | 2.4 GHz | ✅ Battery percentage read on real hardware |
| Additional LIGHTSPEED receivers, Razer Viper Ultimate, ATK, MCHOSE K7 V2 Ultra+, ROG Omni | USB / 2.4 GHz | 🧪 Experimental in source. See [hardware notes](https://github.com/sadwind227/BatteryPet/blob/v0.9.1/docs/HID_ENGINE.zh-CN.md) |
| User-defined Feature/Input adapters | Vendor HID interface | ⚙️ Experimental; local verification required |
| BLE Battery Service (`0x180F` / `0x2A19`) | Bluetooth LE | 🔵 Implemented; successful live read not yet hardware-verified |
| Windows-reported battery | Bluetooth, including some classic devices | 🔵 Native Windows report retrieval verified; online state may be unknown |

The Logitech provider queries receiver slots 1 and 2 using HID++ Unified Battery `0x1004`. Wake a sleeping mouse and refresh if needed. Sleep, reconnect, charging and coexistence with vendor software need broader testing.

Bluetooth readings are collected automatically after Windows pairing. BLE direct reads take priority over Windows reports. Unconfirmed Windows report values are gray and initially appear only in the panel. Bluetooth, HID and adapter tools use C# and Windows APIs. [Bluetooth support and limits](docs/BLUETOOTH.zh-CN.md).

---

## 🧩 Device adapters

```mermaid
flowchart LR
    A["1. Select vendor app"] --> B["2. Local read-only scan"]
    B --> C["3. Export agent task"]
    C --> D["4. Verify 2 real values"]
    D --> E["5. Enable adapter"]
```

The **设备适配** page can analyze selected vendor-client resources locally, export an agent task, and import a declarative adapter candidate. Enabling a candidate requires **two different real battery readings** to match a reliable reference.

Codex, Claude Code, DeepSeek Harness and Hermes have CLI templates; WorkBuddy and other desktop agents can use exported workspace instructions. Install and authenticate the agent separately; its service may receive task contents and consume quota. Current adapters support Feature reads without preparation commands and passive Input reports. Complex handshakes and encrypted protocols remain manual work. [Adapter guide](docs/DEVICE_ADAPTATION.zh-CN.md).

---

## 📊 Resource use and privacy

A v0.4.2 baseline controlled test on a machine with 20 logical processors measured approximately **0.28% total CPU and 64 MiB peak working set** with the default pet animation. Tray-only idle CPU was below the sampling resolution, with a 51 MiB peak working set. These are idle samples; the v0.9.0 Bluetooth helper's query peak is not included. GPU usage and successful hardware-query peaks were not quantified. [Method and limits](docs/PERFORMANCE.zh-CN.md).

Battery monitoring runs locally. A separate GitHub update check runs at startup and every six hours by default. Disable it in the startup settings. Automatic downloads are opt-in and installation is manual. Settings, imported assets, diagnostics and adapter verification records remain under `%LOCALAPPDATA%\BatteryPet`. Review exported evidence before running an external agent.

---

## 🛠️ Build and package

Requires the **.NET 8 SDK** and **Python**:

```powershell
dotnet build -c Release
python -m unittest test_provider.py test_adaptation.py
powershell -ExecutionPolicy Bypass -File scripts/package.ps1 -Version 0.9.1
```

The packaging script uses a reviewed file list, builds the Windows app, and creates program/source ZIPs, SHA-256 checksums and a file inventory in `artifacts/releases/v0.9.1`. It excludes caches, old releases and personal settings.

Optional app checks: `--ui-check`, `--adapt-check`, `--icon-check`. `--demo` uses labeled simulated data and separate settings. [Validation notes](docs/TESTING.zh-CN.md).

---

## 📄 Copyright, license and credits

Copyright © 2026 sadwind227 (清风)

Thank you to everyone who tested devices and shared readings, and to the OpenRazer, Solaar, libratbag, OpenRGB, HIDAPI, Voltide and FerrisPulse communities for publishing public peripheral information. FerrisPulse was used only as a reference for VID/PID and model information. No FerrisPulse source code was copied, modified, or distributed. See [credits and project links](THIRD_PARTY_NOTICES.md).

BatteryPet application source is distributed under [MIT](LICENSE). See [licensing](docs/LICENSING.zh-CN.md). The .NET executable host carries its [upstream license and notices](licenses/dotnet/README.md). The optional sample character image was created by the maintainer, who states that its character is in the public domain and confirms public redistribution rights; its [separate provenance and bundle scope](Examples/CustomPet/SOURCE.md) do not automatically make the image MIT licensed.

The default whales, tray drawings and click tone are produced by BatteryPet code. EZ2.4G, INCOTT Driver, DeepSeek Balance Whale Widget and Coopanion informed research or interaction design. Their application code and artwork are not bundled. [Notices](THIRD_PARTY_NOTICES.md) · [File and rights review](docs/COPYRIGHT_AUDIT.zh-CN.md).

Report issues with your device model, receiver VID/PID, connection type and the exact error. Remove device serials and personal paths from diagnostics before sharing.

> Development status: the unused third-party decoder is excluded from this MIT version; no new Rapoo compatibility is claimed.

### Reliability documentation

For v0.8.1: [operations and offline acceptance](docs/RELIABILITY_OPERATIONS.zh-CN.md), [improvement backlog](docs/RELIABILITY_IMPROVEMENTS.zh-CN.md), and [engineering specification](docs/RELIABILITY_ENGINEERING.zh-CN.md) (Chinese). R1–R4 are implemented with offline coverage and a basic read-only smoke test passed. Charging, plug/unplug, sleep recovery, G HUB coexistence, multi-monitor and long-run validation remain deferred.
