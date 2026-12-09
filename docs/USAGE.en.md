# Usage

[中文](USAGE.md) | **English**

Download the versioned EXE from [Releases](https://github.com/youshidada/usb-serial-driver-installer/releases/latest), copy it to a Windows computer, and open it. No external driver directory or development runtime is needed.

## Interface labels

| Chinese label | Meaning |
| --- | --- |
| 选择需要的驱动 | Select driver packages |
| 全选 / 取消 | Select all / deselect all |
| 一键安装所选驱动 | Install selected drivers |
| 准备就绪 | Ready |
| 等待安装 / 正在安装 | Waiting / installing |
| 已添加 / 已存在 | Package added or already present |
| 未完成 · 查看日志 | Not completed; check the log |
| 设备管理器 | Device Manager |
| 安装日志 | Installation log |

Compatible packages are checked by default. Deselect any packages you do not want, then click the blue install button and approve the Windows administrator prompt. On ARM64, the bundled FTDI package is unavailable and cannot be selected. The other driver files include ARM64 support, subject to the vendor's chip and OS requirements.

When installation finishes, reconnect your USB device and look under Device Manager → Ports (COM & LPT). COM numbers can differ between computers or USB ports.

The wrapper requires Windows 10 1803 or later, or Windows 11, with the built-in .NET Framework desktop components. Its UI currently uses Chinese. It is not publisher-signed; vendor driver signatures are preserved. The wrapper does not initiate a reboot; save your work and restart manually if Windows reports that one is required.

Logs and extracted vendor files are retained in %ProgramData%/USBSerialDriverSetup/<date-id>/. For PL2303, the wrapper checks the vendor program's exit status and its silent-install result log. If an existing installation changes the vendor maintenance flow, open the retained vendor EXE in Drivers/05_PL2303 and follow its wizard.

Older PL2303 TA/TB chips do not support Windows 11. Adding a package to the Windows driver store does not prove that a disconnected device is functional. Local checks cover bundle integrity and UI behavior; physical installation on multiple target computers remains unverified.
