# 第三方驱动 / Third-party drivers

本仓库包含以下原厂驱动文件。驱动文件、目录签名、厂商程序和包内许可保持原样；公开仓库不会改变第三方许可。FTDI 的许可文字位于其原始 INF 头部，其他说明随原厂包保留。

This repository bundles the following vendor driver files. Driver contents, catalogs, vendor executables and included license notices are preserved. Publishing this repository does not change third-party licenses. FTDI's license text is retained in the original INF headers; other vendor documents remain with their packages.

| 驱动 / Package | 版本 / Version | 来源 / Source |
| --- | --- | --- |
| Silicon Labs CP210x | 11.5.0.417 | [Microsoft Update Catalog](https://www.catalog.update.microsoft.com/Search.aspx?q=cp210x) |
| WCH CH340 / CH341 | 3.9.2024.09 | [WCH-IC official release](https://github.com/WCH-IC/download/releases/download/CH341/CH341SER.ZIP) |
| FTDI | 2.12.36.20 | Vendor package obtained through the [REDZ support mirror](https://redz-sc.com/en/support/driver); catalogs signed by Microsoft Windows Hardware Compatibility Publisher |
| WCH CH343 / CH910x | 2.1.2025.08 | [WCH-IC official release](https://github.com/WCH-IC/download/releases/download/CH343/CH343SER.ZIP) |
| Prolific PL2303 / PL23xx | Installer 4.5.0.0 | [Prolific product support](https://www.prolific.com.tw/en/products/smart-i-o-solution-en/usb-1-1-to-uart-serial-printer/) |

原始文件校验值见 drivers/SHA256校验.txt。Prolific 的 prolific-4500.iss 来自同一原厂 EXE 的 /extract_all 结果，GUID 与安装包一致。只整理驱动运行所需的公开厂商包，不包含开发电脑的已安装驱动备份。

Original hashes are recorded in drivers/SHA256校验.txt. prolific-4500.iss was extracted from the same Prolific EXE and uses its matching product GUID. Installed-driver backups from the development computer are excluded.
