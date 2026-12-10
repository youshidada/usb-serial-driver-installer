# Usage

[中文](USAGE.md) | **English**

The current stable version is v1.3.0, updated 2026-12-10. Copy the standalone EXE to the target Windows computer; driver files are embedded.

## Automatic detection

The first tab, 自动检测, scans connected devices, complete hardware IDs, installed driver versions and device status. Click 重新检测 to refresh after connecting a device. The scan itself does not install drivers.

The blue 自动安装缺失驱动 button requests administrator elevation and builds a fresh plan. Only devices reporting a missing driver (Windows problem code 28), with an exact bundled match and a supported architecture, are eligible. Healthy, disabled, otherwise abnormal and unknown devices are excluded. Multiple devices sharing a package are deduplicated; new serial child devices are checked after bus installation.

For INF packages, automatic mode stages the files and asks Windows to install the best matching staged driver on the missing device instance. Prolific uses its original vendor installer, which may also service other matching Prolific devices. The final scan reports remaining missing drivers and other device errors separately. A healthy driver state does not verify physical serial communication.

Both modes display “正在确认设备状态” (confirming device state) after installation. Read-only scans wait for at least approximately 2.4 seconds and require three consecutive healthy stable snapshots before finishing early. Unready devices are checked up to 20 times, with approximately 12 seconds of waiting. Persistent errors remain errors; absent devices or changing state are reported as unconfirmed.

## Manual installation

The second tab, 手动安装, shows driver names, models, versions and checkboxes in a flat grid grouped by brand. Select packages directly without expanding a group; none are checked by default. 全选 / 清空 selects or clears packages available for the current architecture.

WCH groups CH340/CH341, CH343/CH910x, CH348/CH9344 and CH382/CH384 together. Silicon Labs, FTDI, Prolific, MaxLinear / Exar and STMicroelectronics have separate groups: nine families across six brands.

Click 安装所选驱动, approve elevation, and reconnect the device afterward. Check its COM number under Device Manager → Ports (COM & LPT).

## Application updates (v1.3.0 onward)

Normal startup checks this project's latest stable GitHub Release in the background. The footer supports manual retries. A newer release shows both versions and full plain-text release notes; drafts, prereleases and older versions are excluded. Checking downloads metadata only.

Click 下载更新 (Download update) and choose a destination to download the versioned EXE. Closing the update window cancels a download. Size, SHA-256 and executable format are checked before saving. Close the older application and run the new file manually; the application does not automatically execute or replace itself. Downloads and driver installation cannot run concurrently.

Checks time out after eight seconds; offline/API failures do not block device detection or offline driver installation. The release-page button opens GitHub in a browser as an alternative. Published v1.2.1 lacks this feature: manually obtain an update-capable build first.

## Project and logs

The title shows the version and update date. The clickable [GitHub project link](https://github.com/youshidada/usb-serial-driver-installer) at the bottom opens the repository for updates and issue reports. The interface currently uses Chinese; documentation provides Chinese / English navigation links.

Logs and extracted files remain under %ProgramData%/USBSerialDriverSetup/<date-id>/. Existing Prolific installations may use a different maintenance flow; if automatic installation fails, consult its log and use the retained vendor wizard.

Requires Windows 10 1803 or later / Windows 11 and the built-in .NET Framework desktop components. The wrapper is not publisher-signed; vendor signatures remain unchanged. The application does not initiate a restart. Self-tests do not install real device drivers; full hardware coverage across all bundled driver families is not yet verified.
