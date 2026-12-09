# Build and release

[中文](DEVELOPMENT.md) | **English**

Build on Windows using the system .NET Framework 4.x C# compiler. Node.js and Python are unnecessary. From the repository root:

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\verify.ps1
~~~

The build reads the application version from version.json, generates assembly and Windows manifest versions, and writes outputs to dist. Driver inputs are the five packages under drivers. Every vendor file is checked against the original checksum manifest; CAT / EXE Authenticode signatures are validated. The installer checks all 86 embedded files again before installation.

verify.ps1 runs the final EXE in self-test mode. It checks extraction and hashes, simulated x86/x64/ARM64 package eligibility, default selection, deselection, empty-selection disabling and selection argument validation. It renders the actual WPF controls to a PNG without elevation or device installation.

## Publishing a version

1. Update version.json, both changelogs, the usage guide and releases/vVERSION.md.
2. Build, run verification, review the screenshot and commit the changes.
3. Create and push an annotated vVERSION tag matching version.json exactly.

~~~powershell
git tag -a v1.1.0 -m "Release v1.1.0"
git push origin main
git push origin v1.1.0
~~~

GitHub Actions checks the tag against the application version, builds on Windows, and runs verification. Only successful verification proceeds to a draft release with the versioned EXE, SHA256SUMS.txt, build information, usage guides, verification report and screenshot. The release is published after uploads finish. Existing versions are not overwritten automatically. Workflow logs, tags and commits provide release provenance.

## Installation implementation

CP210x, WCH and FTDI use [Windows PnPUtil](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-command-syntax) with /add-driver <specific-INF> /install. FTDI processes bus and port INFs in order; WCH uses its WIN 1X files. Original INFs and catalogs are preserved.

The Prolific response file comes from extraction-only mode of the exact vendor 4.5.0.0 installer. The wrapper uses /s /Clone_wait /f1 and /f2 as documented by [InstallShield](https://docs.revenera.com/installshield30helplib/helplibrary/IHelpSetup_EXECmdLine.htm), checking both the process exit status and ResponseResult / ResultCode. Missing success evidence is reported as incomplete, with the original wizard retained for manual use.

Files and logs are retained under %ProgramData%/USBSerialDriverSetup/ in separate run directories. The cache parent directory grants write access to Administrators and SYSTEM and read access to standard users. These checks do not replace physical device acceptance on target computers.
