# USB Serial Driver Installer

[中文](README.md) | **English**

A compact offline USB serial driver installer for Windows. It detects the Windows version and native processor architecture, selects compatible bundled drivers by default, and lets you deselect individual packages before installation.

[Download](https://github.com/youshidada/usb-serial-driver-installer/releases/latest) · [Usage](docs/USAGE.en.md) · [Changelog](CHANGELOG.en.md) · [Build and release](docs/DEVELOPMENT.en.md)

![Compact installer](assets/installer.png)

## Getting started

1. Download the EXE whose name starts with USBSerialDriverSetup from Releases.
2. Copy that single EXE to the target Windows computer and open it. Node.js, Python and external driver files are unnecessary; driver files are bundled for offline installation.
3. Keep the default selection or deselect unwanted drivers, then click the blue install button.
4. Approve Windows administrator elevation and wait for each selected package to finish.
5. Reconnect the device and check its COM number under Ports (COM & LPT) in Device Manager.

The installer interface currently uses Chinese. This repository's introduction, usage guide, changelog and release notes are available in Chinese and English using the language links.

## Included packages

| Package | Version | Bundled architectures |
| --- | --- | --- |
| Silicon Labs CP210x | 11.5.0.417 | x86 / x64 / ARM64 |
| WCH CH340 / CH341 | 3.9.2024.09 | x86 / x64 / ARM64 |
| FTDI bus and serial port | 2.12.36.20 | x86 / x64 |
| WCH CH343 / CH910x | 2.1.2025.08 | x86 / x64 / ARM64 |
| Prolific PL2303 / PL23xx | Vendor installer 4.5.0.0 | Selected by the vendor installer |

Requires Windows 10 version 1803 (build 17134) or later, or Windows 11, with the built-in .NET Framework desktop components. Running on ARM64 also depends on the target system's .NET Framework support. Local execution was verified on x64; other architectures were checked through package-selection logic only.

## Version history

Each release includes a version tag, Chinese and English release notes, a versioned EXE, SHA256 checksums, build information and a verification report. See the [English changelog](CHANGELOG.en.md) or [中文更新记录](CHANGELOG.md). Pushing a version tag matching version.json triggers GitHub Actions to build, verify and publish the release. Existing releases are not overwritten automatically.

## Installation details

The status “已添加 / 已存在” means that the driver package was added or already exists. Actual device operation depends on the chip revision, hardware IDs and Windows driver selection. Older PL2303 TA/TB chips do not support Windows 11. An existing Prolific installation may enter a different maintenance flow; consult its log and use the retained vendor installer when needed.

The wrapper EXE is not publisher-signed and Windows may show an unknown publisher prompt. Vendor signatures remain unchanged. Builds validate original SHA256 checksums and CAT / EXE signatures; embedded files are checked again before installation. Extracted files and logs are retained under %ProgramData%/USBSerialDriverSetup/. The wrapper does not initiate a reboot.

Resource verification, architecture selection and UI controls have been checked. Installation with physical devices on multiple computers has not yet been validated. See [third-party driver records](docs/THIRD_PARTY_DRIVERS.md) for package origins and vendor notices.
