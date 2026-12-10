# Changelog

[中文](CHANGELOG.md) | **English**

## 1.3.0 — 2026-12-10 (stable)

- Check this project's latest stable GitHub Release asynchronously on normal startup, using numeric version comparison and excluding drafts/prereleases.
- Show newer versions and full release notes; add a footer check/retry control.
- Download a versioned EXE only after an explicit click and destination selection. Validate size, SHA-256 and executable format before saving; support cancellation without automatically launching or replacing the application.
- Keep offline driver installation independent of network/API failures. Downloads and driver installation cannot run concurrently.
- Add coverage for metadata-only requests, versions, release selection, offline/API failures, notes, click-gated downloads, integrity and safe cancellation.
- Update stable version records, bilingual documentation, release notes and screenshots. Versions v1.2.1 and earlier need a first manual download of v1.3.0.

## 1.2.1 — 2026-12-10 (stable)

- Fixed transient serial-device errors shown immediately after installation that disappeared only after a manual rescan.
- Both install modes now confirm state with repeated read-only scans: wait at least 2.4 seconds and require three consecutive healthy stable snapshots; retry up to 20 times, with approximately 12 seconds of waiting.
- Persistent errors remain visible. Disappearing devices, changing state and failed scans are reported as unconfirmed instead of falsely successful.
- Confirmation does not reinstall, restart or disable devices.
- Added regression checks for recovery, disappearing/reappearing devices, scan failures, oscillating state and persistent errors.
- Includes the four added driver families, automatic detection, flat manual manufacturer groups and GitHub project link developed in the 1.2.0 preview.
- Updated version/date and bilingual documentation, with SHA256 checksums, source commit and build verification records.

## 1.2.0 — 2026-12-09 (local preview only; no separate release)

- Added CH348/CH9344 multi-port, CH382/CH384 PCIe, MaxLinear XR21 and ST-LINK packages, bringing the catalog to nine families.
- Added a default automatic detection tab using exact hardware IDs, installed versions and device problem codes to plan missing drivers only.
- Rescan after elevation; stage INF files before installing them on still-missing device instances, including newly exposed serial children.
- Added a manual tab with six flat manufacturer sections, visible names/models/versions and direct checkboxes in rows and columns; nothing is preselected.
- Added version/update date to the title and a clickable GitHub project link in the footer.
- Added simulated installation-backend regression checks, a live read-only scan and bilingual documentation. This became the basis of 1.2.1 and was not released separately.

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
