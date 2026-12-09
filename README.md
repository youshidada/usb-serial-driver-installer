# USB 串口驱动安装器

**中文** | [English](README.en.md)

一个小巧的 Windows USB 串口驱动离线安装器。打开后自动识别 Windows 版本和处理器架构，默认勾选当前系统适用的驱动；可以取消任意项目，再一键安装。

[下载安装包](https://github.com/youshidada/usb-serial-driver-installer/releases/latest) · [使用说明](docs/USAGE.md) · [更新记录](CHANGELOG.md) · [构建与发布](docs/DEVELOPMENT.md)

![紧凑版安装界面](assets/installer.png)

## 使用

1. 在 Releases 下载名称以 USBSerialDriverSetup 开头的 EXE。
2. 复制到目标 Windows 电脑，双击打开。无需复制其他文件、安装 Node.js 或 Python，也不需要下载驱动。
3. 保留默认勾选，或取消不需要的驱动，然后点击“一键安装所选驱动”。
4. 允许 Windows 管理员授权，等待各项处理完成。
5. 重新插拔设备，在设备管理器的“端口 (COM 和 LPT)”中查看 COM 号。

## 内置驱动

| 驱动 | 版本 | 包含架构 |
| --- | --- | --- |
| Silicon Labs CP210x | 11.5.0.417 | x86 / x64 / ARM64 |
| WCH CH340 / CH341 | 3.9.2024.09 | x86 / x64 / ARM64 |
| FTDI 总线及串口 | 2.12.36.20 | x86 / x64 |
| WCH CH343 / CH910x | 2.1.2025.08 | x86 / x64 / ARM64 |
| Prolific PL2303 / PL23xx | 原厂安装包 4.5.0.0 | 原厂程序选择匹配版本 |

系统要求为 Windows 10 1803（17134）及以上或 Windows 11，并保留系统自带的 .NET Framework 桌面组件。ARM64 运行也取决于目标系统的 .NET Framework 支持；本机验证使用 x64，其他架构仅验证了选择逻辑。

## 版本与记录

每个正式版本包含版本标签、中文和英文发布说明、带版本号的 EXE、SHA256 校验文件、构建信息和验证报告。完整变更保存在 [中文更新记录](CHANGELOG.md) 与 [English changelog](CHANGELOG.en.md)。推送与 version.json 一致的版本标签后，GitHub Actions 自动构建、校验并发布 Release；同一版本不会自动覆盖。

## 安装说明

“已添加 / 已存在”表示驱动包已加入系统或系统已有该包。实机识别结果取决于芯片、硬件 ID 和 Windows 的驱动匹配，不代表未连接设备已通过实测。PL2303 的旧版 TA/TB 芯片不支持 Windows 11；已有 Prolific 安装可能进入维护流程，需要根据日志运行保留的原厂向导。

主安装器尚未使用发布者证书签名，Windows 可能提示“未知发布者”。原厂驱动签名保持原样，构建时检查原始 SHA256 和 CAT / EXE 签名，安装前再次校验内置文件。日志和解压文件保存在 %ProgramData%/USBSerialDriverSetup/，安装器不会主动重启电脑。

本项目已验证资源校验、架构选择和界面操作，尚未完成多台实体电脑的实际驱动安装验收。第三方驱动的来源、原厂许可与说明见 [第三方驱动记录](docs/THIRD_PARTY_DRIVERS.md)。
