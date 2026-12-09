# 构建与发布

**中文** | [English](DEVELOPMENT.en.md)

在 Windows 中使用系统 .NET Framework 4.x C# 编译器构建；无需安装 Node.js 或 Python。克隆仓库后在根目录执行：

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\verify.ps1
~~~

构建脚本从 version.json 读取唯一的应用版本，生成程序集和 Windows 清单版本，并输出到 dist。原始驱动来自 drivers 的 01 至 05 目录，构建前对每个文件比对 SHA256校验.txt，并检查 CAT / EXE 的数字签名。旧系统和仅适用于某台电脑的备份不参与安装流程。程序安装前再次校验全部 86 个内置文件。

verify.ps1 使用最终 EXE 的自检模式，验证资源解压、x86/x64/ARM64 选择逻辑、默认全选、单项取消、空选禁用和选择参数校验，同时生成实际 WPF 控件的截图。它不会请求提权或执行设备驱动安装。

## 发布新版本

1. 修改 version.json 中的版本和日期，更新 CHANGELOG.md、CHANGELOG.en.md、使用说明以及对应的 releases/v版本号.md。
2. 本地构建、自检，检查界面截图，然后提交代码。
3. 创建与 version.json 完全一致的版本标签并推送，例如：

~~~powershell
git tag -a v1.1.0 -m "Release v1.1.0"
git push origin main
git push origin v1.1.0
~~~

GitHub Actions 验证标签与应用版本一致后，在 Windows 上构建并自检；全部通过才创建草稿 Release，上传带版本号的 EXE、SHA256SUMS.txt、构建信息、使用说明、自检记录和截图，最后公开发布。工作流会拒绝覆盖已有版本。工作流运行和 Git 提交可追踪每次发布的源代码与验证结果。

## 安装实现

CP210x、WCH 与 FTDI 使用 [Windows PnPUtil](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-command-syntax) 的 /add-driver <具体INF> /install。FTDI 按顺序处理总线和串口 INF；WCH 使用 WIN 1X 目录，保留原始 INF 和 CAT。

Prolific 应答文件来自原厂 4.5.0.0 安装包的只解压模式。按照 [InstallShield 参数说明](https://docs.revenera.com/installshield30helplib/helplibrary/IHelpSetup_EXECmdLine.htm) 使用 /s /Clone_wait /f1 和 /f2，核对程序返回值及 ResponseResult 的 ResultCode。缺少成功记录时报告未完成，保留原厂向导供手动处理。

解压和日志写入 %ProgramData%/USBSerialDriverSetup/ 的独立运行目录。缓存父目录限制为管理员及 SYSTEM 可写、普通用户只读。测试不能替代目标电脑上的真实设备验收。
