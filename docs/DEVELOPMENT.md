# 构建与测试

**中文** | [English](DEVELOPMENT.en.md)

当前正式版为 v1.3.0，version.json 的 channel 为 stable。公开发布工作流会拒绝开发中的 preview 版本。

在 Windows 仓库根目录执行：

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\verify.ps1
~~~

构建使用系统 .NET Framework 4.x C# 编译器。driver-catalog.json 定义品牌、名称、版本与各架构的安装入口；构建脚本从原始 INF 的型号条目提取完整硬件 ID，保留更具体的 REV / MI 信息，忽略注释与纯并口型号。原始驱动不被修改，安装前后都遵循 Windows 的匹配规则。

本版校验 129 个厂商文件的 SHA256 和 CAT / EXE 签名，并附带同版本 Prolific 原厂应答文件，共 130 个内置文件。版本号由 version.json 生成到程序集、Windows 清单、窗口标题和输出文件名；日期也显示在标题中。

## 模块

- Catalog.cs：读取内嵌目录，以完整硬件 ID 匹配并选择更具体的型号。
- DeviceScanner.cs：通过 SetupAPI 枚举在场设备，读取硬件 ID、Config Manager 状态和已装版本，不打开 COM 端口。
- Installation.cs：安装流程和可替换后端，自动计划只接受问题码 28、精确匹配和架构适用的设备。
- Installer.cs / Installer.xaml：默认自动检测页、按厂家多行多列平铺的手动页、版本日期和 GitHub 链接。
- SelfTest.cs：资源、匹配、自动计划、拔出/新增子设备、手动选择、只读实机扫描和界面检查。

自检会验证默认窗口下 9 项驱动都已布局且无需展开、滚动。如果当前图形会话连独立纯色探针也无法渲染，报告会明确记录 PNG 预览不可用，并移除该路径上的旧预览；控件与布局检查仍执行。正式发布流程仍要求本次构建的截图附件存在。

## 安装边界

自动模式在管理员授权后重新扫描。普通 INF 用 [PnPUtil](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-command-syntax) 先入驱动库，不附加 /install；随后重新确认设备仍缺失、型号仍匹配，再用 [DiInstallDevice](https://learn.microsoft.com/en-us/windows/win32/api/newdev/nf-newdev-diinstalldevice) 针对该设备实例安装。最多检查三轮新出现的同包串口子设备，不对未知设备强制绑定。

手动模式仅处理用户勾选的包，使用 /add-driver <INF> /install。Prolific 使用原厂 InstallShield 静默安装及原厂应答文件，核对退出码和 ResultCode=0；厂商程序可能同时处理该系列其他匹配设备。已有安装的维护流程不接受该应答文件时，报告未完成并保留原厂向导。

所有真实驱动操作只在用户点击安装并获得管理员权限后执行。自检使用模拟后端验证流程；实机部分只读扫描，不更改设备驱动。最终安装后重新检测，分别报告剩余缺失和其他设备异常。

安装后的状态确认由两种安装模式共享：每次等待 600 毫秒，至少 4 次，要求连续 3 份目标设备状态快照一致且正常。存在异常或缺少已见目标时最多等待 20 次；持续错误仍显示错误，检测失败、状态变化或目标消失则返回待确认。稳定比较包括实例 ID、问题码、驱动版本和服务名，不比较扫描时间。确认阶段只读，不重复安装。

## 更新模块与验证

Updates.cs 使用匿名 GitHub REST latest-release 接口，校验来源、正式标签、资产名称与地址；下载只允许 GitHub HTTPS 及其资产域名，限制重定向次数、长度和耗时。优先读取 API 的 SHA-256 digest，否则在用户点击后获取同版本 SHA256SUMS.txt。保存时先校验同目录临时文件，再通过 Windows 文件替换操作保存用户确认的目标文件；不执行新 EXE。

UpdateUi.cs / UpdateWindow.xaml 提供版本提示、只读纯文本说明、保存位置选择、下载进度与取消。普通启动与设备扫描并行检查；管理员安装重启不重复检查。UpdateTests.cs 覆盖解析、版本、预发布排除、元数据请求边界、离线/API 失败、说明显示、点击前不下载、文件校验和取消保存。自检不访问真实更新服务器、不下载真实 EXE。

单独验证真实 API（只读版本信息，不下载安装包）：

~~~powershell
Start-Process .\dist\USBSerialDriverSetup-v1.3.0.exe -ArgumentList '--check-update', 'github-check.txt' -WindowStyle Hidden -Wait
~~~

## 发布步骤

确认要发布后，更新 channel 与中英文记录、核对版本，提交代码并推送对应的 v版本号 标签。工作流构建、自检、上传附件后发布；本地 preview 不会直接公开。日志及源提交哈希随正式构建记录保留。
