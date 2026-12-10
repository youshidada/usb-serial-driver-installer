# USB 串口驱动安装器

**中文** | [English](README.en.md)

自动检测设备缺少的串口驱动，也可以按厂家平铺勾选安装。所有驱动文件内置在一个 Windows EXE 中，可离线使用。

当前正式版本为 **v1.2.1**，更新时间 **2026-12-10**。修复安装后短暂显示串口异常的问题，安装结束会自动复检设备状态。

[GitHub 项目](https://github.com/youshidada/usb-serial-driver-installer) · [已发布版本](https://github.com/youshidada/usb-serial-driver-installer/releases/latest) · [使用说明](docs/USAGE.md) · [更新记录](CHANGELOG.md) · [构建说明](docs/DEVELOPMENT.md)

![自动检测页面](assets/installer.png)

## 自动检测

打开后默认扫描已连接设备，显示设备名称、硬件 ID、驱动版本和状态。“自动安装缺失驱动”只处理确实缺少驱动、有精确匹配包且架构适用的设备。正常、已禁用、其他异常和未知型号不会混入自动安装计划。管理员授权后重新检测，安装完成后再次检查设备。

普通 INF 驱动先加入系统驱动库，再安装到仍缺失的设备实例。Prolific 使用原厂安装程序，可能同时处理本系列的其他匹配设备。程序会报告剩余缺失和其他异常，不把驱动包已添加等同于实机通信已验证。

安装后自动等待并连续确认设备状态，避免刚安装完成时的短暂异常。等待至少约 2.4 秒；未就绪时最多等待约 12 秒，持续异常或设备消失仍会明确提示。此阶段不重复安装驱动。

## 手动安装

第二个 Tab 按厂家分区，以多行多列平铺 **驱动名称、型号、版本和复选框**，无需展开即可选择。默认不勾选任何项目；“全选 / 清空”只操作当前架构可用的项目。

![手动安装页面](assets/manual.png)

| 厂家 | 驱动名称 / 型号 | 版本 |
| --- | --- | --- |
| 沁恒 WCH | CH340 / CH341 | 3.9.2024.09 |
| 沁恒 WCH | CH343 / CH910x | 2.1.2025.08 |
| 沁恒 WCH | CH348 / CH9344 多串口 | 2.2.2025.03 |
| 沁恒 WCH | CH382 / CH384 PCIe | 1.6.2025.05 |
| Silicon Labs | CP210x | 11.5.0.417 |
| FTDI | USB Serial 总线与串口 | 2.12.36.20 |
| Prolific | PL2303 / PL23xx 原厂程序 | 4.5.0.0 |
| MaxLinear / Exar | XR21 USB UART | 2.7.0.0 |
| STMicroelectronics | ST-LINK 虚拟串口 / 调试 / Bridge | 2.0.2 |

## 系统与记录

支持 Windows 10 1803 及以上、Windows 11，以及系统 .NET Framework 桌面组件。x86 / x64 包含 9 类驱动，ARM64 有 5 类可选；运行也取决于目标系统的 .NET Framework 支持。

标题显示版本和更新时间，窗口底部的 GitHub 地址可以点击访问。中英文说明通过页面上方的语言链接切换。日志和解压文件位于 %ProgramData%/USBSerialDriverSetup/。

构建时检查 129 个原厂文件的 SHA256 和 CAT / EXE 签名，安装前再次验证 130 个内置文件。自检覆盖缺失计划、异常排除、设备拔出、新增子设备、安装后状态确认和界面操作；尚未完成全部九类驱动在多台实体电脑上的验收。

主安装器尚未使用发布者证书签名，原厂签名保持原样。安装器不会主动重启电脑。第三方来源与许可记录见 [驱动来源](docs/THIRD_PARTY_DRIVERS.md)。
