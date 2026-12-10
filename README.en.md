# USB Serial Driver Installer

[中文](README.md) | **English**

Detect missing serial drivers automatically or select packages directly from a flat manufacturer layout. The standalone Windows EXE contains the driver files for offline use.

The current stable version is **v1.2.1**, updated **2026-12-10**. It fixes transient device errors immediately after installation by automatically confirming device state.

[GitHub project](https://github.com/youshidada/usb-serial-driver-installer) · [Published releases](https://github.com/youshidada/usb-serial-driver-installer/releases/latest) · [Usage](docs/USAGE.en.md) · [Changelog](CHANGELOG.en.md) · [Build guide](docs/DEVELOPMENT.en.md)

![Automatic detection](assets/installer.png)

## Automatic detection

The default tab scans connected devices and displays names, complete hardware IDs, installed versions and device status. Automatic installation requires a missing-driver status, an exact bundled match and a compatible architecture. Healthy, disabled, otherwise abnormal and unknown devices are excluded. A fresh scan runs after elevation, and device state is checked again afterward.

INF packages are staged first, then installed on device instances that still lack a driver. Prolific uses its original installer, which may also service other matching devices in that family. Remaining missing drivers and other device errors are reported separately; adding a package does not verify physical communication.

After installation, repeated read-only scans wait for stable device state instead of immediately displaying a transient error. Confirmation waits at least approximately 2.4 seconds and retries for up to approximately 12 seconds. Persistent errors and disappeared devices remain visible; this phase does not repeat driver installation.

## Manual installation

The second tab displays **driver names, models, versions and checkboxes directly**, arranged in rows and columns by manufacturer. No expansion is required and nothing is checked by default. Select all / clear affects packages supported by the current architecture.

![Manual installation](assets/manual.png)

| Manufacturer | Package / models | Version |
| --- | --- | --- |
| WCH | CH340 / CH341 | 3.9.2024.09 |
| WCH | CH343 / CH910x | 2.1.2025.08 |
| WCH | CH348 / CH9344 multi-port | 2.2.2025.03 |
| WCH | CH382 / CH384 PCIe | 1.6.2025.05 |
| Silicon Labs | CP210x | 11.5.0.417 |
| FTDI | USB Serial bus and port | 2.12.36.20 |
| Prolific | PL2303 / PL23xx vendor installer | 4.5.0.0 |
| MaxLinear / Exar | XR21 USB UART | 2.7.0.0 |
| STMicroelectronics | ST-LINK VCP / debug / bridge | 2.0.2 |

## System requirements and records

Requires Windows 10 1803 or later / Windows 11 and the built-in .NET Framework desktop components. Nine families are available on x86 / x64; five are available on ARM64, subject to the target system's .NET Framework support. The application interface currently uses Chinese; documentation provides Chinese / English links.

The title includes the version and update date. The footer links to the GitHub repository. Logs and extracted files remain under %ProgramData%/USBSerialDriverSetup/.

Builds validate original hashes and CAT / EXE signatures for 129 vendor files. All 130 embedded files are verified again before installation. Self-tests cover missing-only plans, abnormal-device exclusion, disconnection, newly exposed child devices, post-install state confirmation and UI controls. All nine driver families have not yet been validated across multiple physical computers.

The wrapper is not publisher-signed; vendor signatures are preserved. The application does not initiate a restart. See [third-party records](docs/THIRD_PARTY_DRIVERS.md) for origins and notices.
