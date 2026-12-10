# Build and test

[中文](DEVELOPMENT.md) | **English**

The current stable release is v1.3.0 with the stable channel in version.json. The release workflow rejects development preview builds.

From the repository root on Windows:

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\verify.ps1
~~~

The build uses the system .NET Framework C# compiler. driver-catalog.json defines brands, names, versions and per-architecture installation entry points. Complete hardware IDs are extracted from original INF model entries, preserving revision/interface specificity and excluding comments and pure parallel-port models. Vendor files are unchanged.

This version verifies hashes and CAT / EXE signatures for 129 vendor files and includes the matching Prolific response file: 130 embedded files in total. version.json supplies assembly, manifest, window and filename versions plus the displayed update date.

## Modules

- Catalog.cs loads the embedded inventory and chooses the most specific exact hardware-ID match.
- DeviceScanner.cs uses SetupAPI and Config Manager to read present devices, status and installed versions without opening COM ports.
- Installation.cs separates installation policy from its backend; automatic plans require problem code 28, an exact match and a supported architecture.
- Installer.cs / Installer.xaml implement the default automatic tab, flat manufacturer grids in the manual tab, version/date and GitHub link.
- SelfTest.cs checks integrity, matching, plans, unplugging/new children, manual selection, a live read-only scan and UI behavior.

The layout check ensures all nine packages fit the default manual page without expansion or scrolling. If even an independent solid-color probe cannot render in the graphics session, the report explicitly records PNG previews as unavailable and removes stale previews at those paths. Control and layout checks still run. Official publication still requires a screenshot from the current build.

## Installation behavior

Automatic mode rescans after elevation. INF packages are first staged using [PnPUtil](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-command-syntax) without /install. Before [DiInstallDevice](https://learn.microsoft.com/en-us/windows/win32/api/newdev/nf-newdev-diinstalldevice) targets an instance, its missing-driver state and exact model match are checked again. Up to three passes handle new serial children belonging to the selected packages; unknown devices are not force-bound.

Manual mode processes only checked packages with /add-driver <INF> /install. Prolific uses the original InstallShield installer and response file, with exit status and ResultCode validation. Its vendor program may service other matching devices in the family. A differing maintenance flow is reported as incomplete, with the original wizard retained.

Real installation requires a user action and administrator elevation. Tests use a simulated backend; live checks only scan and never change device drivers. Final scans report missing drivers and other device errors separately.

Both modes share post-install state confirmation: wait 600 ms per poll, at least four polls, and require three consecutive equal healthy snapshots. Unready or absent targets receive up to 20 polls. Persistent errors stay visible; failed reads, changing state or missing targets return an unconfirmed result. Snapshot comparison includes instance ID, problem code, driver version and service, excluding scan timestamps. Confirmation is read-only and does not reinstall drivers.

## Update module and verification

Updates.cs uses GitHub's anonymous latest-release endpoint and validates stable tags, project origin and versioned asset names/URLs. Downloads use approved GitHub HTTPS hosts with bounded redirects, size and time. SHA-256 comes from the API digest or, only after a download click, the same release's SHA256SUMS.txt. Saving validates a same-directory temporary copy before Windows replaces the user-approved destination. The new EXE is never executed automatically.

UpdateUi.cs / UpdateWindow.xaml provide plain-text notes, destination selection, progress and cancellation. Normal startup checks in parallel with device scanning; elevation restarts do not repeat the check. UpdateTests.cs covers versions, release selection, metadata request boundaries, offline/API failures, notes, no pre-click downloads, integrity and cancelled saves. Self-tests neither contact the real update server nor download real EXEs.

For a separate read-only live API check, run the EXE with --check-update <report-path>. This reports the latest stable version and asset metadata without downloading an installer.

## Publishing

Once publication is authorized, update the channel and bilingual records, review the version, commit, and push the matching vVERSION tag. GitHub Actions then builds, verifies, uploads and publishes. Local preview builds are not published directly. Official builds retain logs and their source commit hash.
