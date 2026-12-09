# Changelog

[中文](CHANGELOG.md) | **English**

## 1.1.0 — 2026-12-09

- First GitHub release, maintained in a dedicated public installer repository.
- Reduced the default window from 1000×810 to 660×640 and consolidated system and installation information.
- Preserved automatic system detection, compatible packages selected by default, individual deselection and installation of selected drivers.
- Added consistent version numbers to the window, EXE properties and release filenames.
- Added Chinese and English introductions, usage guides, changelogs and release notes.
- Added automatic tagged releases with SHA256 checksums, build information and verification reports.
- Used ASCII release filenames so the Chinese usage attachment retains a descriptive name on GitHub.

## 1.0.0 — 2026-12-09 (local build)

- Created a standalone offline EXE bundling CP210x, CH340/CH341, FTDI, CH343/CH910x and PL2303 packages.
- Added Windows and native architecture detection, package selection, administrator elevation and installation logs.
- Added vendor file verification, signature checks and a self-test mode that does not install drivers.
- Distributed locally; no GitHub Release was created for this version.
