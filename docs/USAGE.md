# 使用说明

**中文** | [English](USAGE.en.md)

在 [Releases](https://github.com/youshidada/usb-serial-driver-installer/releases/latest) 下载带版本号的 EXE，复制到目标 Windows 电脑，双击打开即可。驱动文件已内置，无需复制项目或安装开发工具。

1. 查看窗口顶部自动识别的 Windows 版本和处理器架构。
2. 内置驱动默认勾选适用项目，可以取消任意一项，或使用“全选 / 取消”。
3. 点击“一键安装所选驱动”，在 Windows 管理员授权窗口中允许操作。
4. 等待各项目完成，再重新插拔 USB 串口设备。
5. 打开设备管理器，在“端口 (COM 和 LPT)”中查看 COM 号。

“已添加 / 已存在”代表 Windows 已接受该驱动包或已有该包，不代表尚未连接的设备已通过实机验证。不同芯片修订版的系统兼容性请查看厂商说明；旧版 PL2303 TA/TB 不支持 Windows 11。

日志和解压文件保存在 %ProgramData%/USBSerialDriverSetup/<日期-编号>/。已安装 Prolific 时，厂商维护流程可能不接受首次安装应答文件；此时可查看日志，再运行本次 Drivers/05_PL2303 目录保留的原厂向导。

安装器未做发布者代码签名，Windows 可能提示未知发布者；原厂驱动签名保留。程序不会主动重启电脑，如提示需要重启，请保存工作后手动处理。完整离线文字说明见 [使用说明.txt](../使用说明.txt)。
