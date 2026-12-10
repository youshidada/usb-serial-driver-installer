using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class SelfTest
{
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private sealed class FakeBackend : IInstallationBackend
    {
        internal ScanResult Current;
        internal readonly List<string> Staged = new List<string>(), Installed = new List<string>();
        internal bool FailScan, FailStage, Disconnect;
        internal Action<DetectedDevice> AfterInstall;
        internal readonly Queue<object> ScanSequence = new Queue<object>();
        internal int WaitCount;
        public ScanResult Scan()
        {
            if (FailScan) throw new IOException("Simulated enumeration failure");
            if (ScanSequence.Count > 0)
            {
                var next = ScanSequence.Dequeue();
                if (next is Exception) throw (Exception)next;
                Current = (ScanResult)next;
            }
            return Current;
        }
        public void WaitForEnumeration() { WaitCount++; }
        public bool Stage(Driver package, bool automatic) { Staged.Add(package.Id + (automatic ? ":stage-only" : ":manual")); if (FailStage) throw new IOException("Simulated stage failure"); if (Disconnect) Current = new ScanResult(); return false; }
        public bool InstallDevice(DetectedDevice device) { Installed.Add(device.InstanceId); device.ProblemCode = 0; if (AfterInstall != null) AfterInstall(device); return false; }
    }
    private static DetectedDevice Device(string id, Driver package, int problem, bool architecture = true)
    {
        return new DetectedDevice { InstanceId = id, Name = id, Package = package, ProblemCode = problem, ArchitectureSupported = architecture, DriverVersion = "", HardwareIds = package == null ? new[] { @"USB\VID_FFFF&PID_1234" } : new[] { package.HardwareIds.First() } };
    }

    internal static int Verify(string reportPath, bool ui)
    {
        string root = Path.Combine(Path.GetTempPath(), "USBSerialDriverSetup-verify-" + Guid.NewGuid().ToString("N"));
        try
        {
            int count = Bundle.Extract(root); var computer = Computer.Detect(); var packages = Catalog.Load(); var version = Catalog.VersionInfo();
            var report = new StringBuilder("PASS\r\nVersion: " + version["version"] + "\r\nVerified files: " + count + "\r\nSystem: " + computer.Name + " " + computer.Architecture + " build " + computer.Build + "\r\n");
            Check(packages.Length == 9, "Expanded catalog should have nine families");
            foreach (string arch in new[] { "x86", "x64", "ARM64" })
            {
                var simulated = new Computer { Architecture = arch, Build = 22000 };
                int available = packages.Count(simulated.Supports); Check(available == (arch == "ARM64" ? 5 : 9), "Architecture eligibility failed: " + arch);
                report.AppendLine(arch + " compatible packages: " + available);
            }
            Check(!new Computer { Architecture = "x64", Build = 7601 }.Supported, "Old Windows incorrectly accepted");
            Func<string, Driver> get = id => packages.Single(d => d.Id == id);
            Check(Catalog.Match(new[] { @"USB\VID_10C4&PID_EA60" }, packages).Id == "cp210x", "CP210x exact hardware ID matching failed");
            Check(Catalog.Match(new[] { @"USB\VID_1A86&PID_7523", @"USB\VID_1A86&PID_7523&REV_8234" }, packages).Id == "ch343", "Most specific model must win");
            Check(Catalog.Match(new[] { @"USB\VID_1A86&PID_FFFF" }, packages) == null, "Vendor ID alone matched a package");
            Check(Catalog.Match(new[] { @"USB\VID_04E2&PID_1410&MI_00" }, packages).Id == "maxlinear", "MaxLinear matching failed");
            Check(Catalog.Match(new[] { @"USB\VID_0483&PID_374B&MI_02" }, packages).Id == "stlink", "ST virtual COM matching failed");
            Check(Catalog.Match(new[] { @"USB\VID_067B&PID_2303" }, packages).Id == "pl2303", "Prolific matching failed");
            Check(Catalog.Match(new[] { @"USB2MCOM\USBE017_COM_00" }, packages).Id == "wchmulti", "WCH multi-port child matching failed");
            Check(Catalog.Match(new[] { @"PCI\VEN_1C00&DEV_3253" }, packages).Id == "wchpcie", "PCIe bridge matching failed");
            Check(Catalog.Match(new[] { @"PCI\VEN_1C00&DEV_3050" }, packages) == null, "Pure parallel-port card was included");
            var x64 = new Computer { Architecture = "x64", Build = 22000 };
            Check(get("maxlinear").FilesFor(x64).Single().Contains("/x64/"), "Wrong architecture INF selected");
            report.AppendLine("Matching: exact IDs, most-specific revision, USB/PCIe/child devices and architecture-specific INFs passed");

            var fixture = new ScanResult { Devices = new[] { Device("missing-cp-1", get("cp210x"), 28), Device("missing-cp-2", get("cp210x"), 28), Device("healthy-ch", get("ch340"), 0), Device("error-ft", get("ftdi"), 10), Device("unknown-usb", null, 28), Device("unsupported-arm", get("ftdi"), 28, false), Device("unknown-status", get("ch340"), -1) } };
            var backend = new FakeBackend { Current = fixture };
            var installed = InstallationEngine.Run(backend, true, packages, delegate { });
            Check(backend.Staged.SequenceEqual(new[] { "cp210x:stage-only" }), "Automatic installation staged healthy, abnormal, unknown or unsupported drivers");
            Check(backend.Installed.SequenceEqual(new[] { "missing-cp-1", "missing-cp-2" }), "Automatic installation targeted a non-missing device");
            Check(installed.Packages == 1, "Duplicate devices did not deduplicate their driver package");
            Check(installed.VerificationScans >= 4, "Automatic installation skipped post-install confirmation");
            var empty = new FakeBackend { Current = new ScanResult { Devices = new[] { Device("healthy", get("cp210x"), 0) } } };
            InstallationEngine.Run(empty, true, packages, delegate { }); Check(empty.Staged.Count == 0 && empty.Installed.Count == 0, "Healthy system was modified");
            var brokenScan = new FakeBackend { Current = fixture, FailScan = true }; bool rejected = false;
            try { InstallationEngine.Run(brokenScan, true, packages, delegate { }); } catch (IOException) { rejected = true; }
            Check(rejected && brokenScan.Staged.Count == 0, "Enumeration failure allowed installation");
            var disconnect = new FakeBackend { Current = new ScanResult { Devices = new[] { Device("unplugged", get("cp210x"), 28) } }, Disconnect = true };
            var disconnectedResult = InstallationEngine.Run(disconnect, true, packages, delegate { }); Check(disconnect.Installed.Count == 0, "Disconnected device was installed");
            Check(disconnectedResult.VerificationPending && disconnectedResult.UnconfirmedDevices.Length == 1, "Disconnected target was reported as a successful empty scan");
            var failure = new FakeBackend { Current = new ScanResult { Devices = new[] { Device("bad-stage", get("cp210x"), 28) } }, FailStage = true };
            Check(InstallationEngine.Run(failure, true, packages, delegate { }).Errors.Count == 1 && failure.Installed.Count == 0, "Failed staging still installed a device");
            var child = new FakeBackend { Current = new ScanResult { Devices = new[] { Device("bus-parent", get("ftdi"), 28) } } };
            child.AfterInstall = d => { if (d.InstanceId == "bus-parent") child.Current.Devices = child.Current.Devices.Concat(new[] { Device("new-child", get("ftdi"), 28) }).ToArray(); };
            InstallationEngine.Run(child, true, packages, delegate { }); Check(child.Installed.SequenceEqual(new[] { "bus-parent", "new-child" }), "New serial child device was not processed");
            var manual = new FakeBackend { Current = new ScanResult() };
            var manualResult = InstallationEngine.Run(manual, false, new[] { get("wchmulti") }, delegate { }); Check(manual.Staged.SequenceEqual(new[] { "wchmulti:manual" }) && manual.Installed.Count == 0, "Manual selection was ignored");
            Check(manualResult.VerificationScans >= 4, "Manual installation skipped post-install confirmation");
            report.AppendLine("Automatic engine: missing-only plan, healthy/error/unknown exclusion, deduplication, failed scan, unplugging, failed stage and new child devices passed");
            report.AppendLine("Manual engine: only explicitly selected packages were processed");

            var baseline = new ScanResult { Devices = new[] { Device("settling-port", get("cp210x"), 28) } };
            var transient = new FakeBackend { Current = new ScanResult { Devices = new[] { Device("settling-port", get("cp210x"), 0) } } };
            for (int i = 0; i < 7; i++) transient.ScanSequence.Enqueue(new ScanResult { Devices = new[] { Device("settling-port", get("cp210x"), 10) } });
            transient.ScanSequence.Enqueue(new ScanResult());
            transient.ScanSequence.Enqueue(new IOException("Transient enumeration failure"));
            transient.ScanSequence.Enqueue(transient.Current);
            var confirmed = new InstallationResult();
            InstallationEngine.ConfirmDeviceState(transient, new[] { get("cp210x") }, baseline, confirmed, delegate { });
            Check(!confirmed.VerificationPending && confirmed.After.AbnormalCount == 0 && confirmed.UnconfirmedDevices.Length == 0 && confirmed.VerificationScans == 12, "Transient post-install error/disappearance did not recover automatically");
            Check(transient.Staged.Count == 0 && transient.Installed.Count == 0, "Post-install confirmation repeated driver installation");

            var wobble = new FakeBackend { Current = new ScanResult { Devices = new[] { Device("settling-port", get("cp210x"), 0) } } };
            wobble.ScanSequence.Enqueue(wobble.Current);
            wobble.ScanSequence.Enqueue(wobble.Current);
            wobble.ScanSequence.Enqueue(new ScanResult { Devices = new[] { Device("settling-port", get("cp210x"), 10) } });
            wobble.ScanSequence.Enqueue(wobble.Current);
            var wobbled = new InstallationResult();
            InstallationEngine.ConfirmDeviceState(wobble, new[] { get("cp210x") }, baseline, wobbled, delegate { });
            Check(wobbled.VerificationScans == 6 && !wobbled.VerificationPending, "A transient healthy snapshot finished confirmation too early");

            var persistent = new FakeBackend { Current = new ScanResult { Devices = new[] { Device("settling-port", get("cp210x"), 10) } } };
            var failedState = new InstallationResult();
            InstallationEngine.ConfirmDeviceState(persistent, new[] { get("cp210x") }, baseline, failedState, delegate { });
            Check(failedState.VerificationScans == InstallationEngine.ConfirmationLimit && failedState.After.AbnormalCount == 1, "Persistent hardware error was suppressed or polling was unbounded");

            var missingTarget = new FakeBackend { Current = new ScanResult() };
            var missingResult = new InstallationResult();
            InstallationEngine.ConfirmDeviceState(missingTarget, new[] { get("cp210x") }, baseline, missingResult, delegate { });
            Check(missingResult.VerificationPending && missingResult.UnconfirmedDevices.Length == 1 && missingResult.VerificationScans == InstallationEngine.ConfirmationLimit, "Disappeared target was treated as healthy");

            var failedRead = new FakeBackend { Current = baseline, FailScan = true };
            var unreadableResult = new InstallationResult();
            InstallationEngine.ConfirmDeviceState(failedRead, new[] { get("cp210x") }, baseline, unreadableResult, delegate { });
            Check(unreadableResult.VerificationPending && unreadableResult.VerificationScans == InstallationEngine.ConfirmationLimit, "Failed verification scans were reported as confirmed");
            report.AppendLine("Post-install confirmation: transient errors, missing/reappearing devices, failed reads, state oscillation, bounded permanent errors and read-only retries passed for both install modes");

            UpdateTests.Verify(report, root);
            var live = DeviceScanner.Scan(computer, packages);
            report.AppendLine("Live read-only scan: " + live.Devices.Length + " relevant devices, " + live.MissingCount + " missing, " + live.AbnormalCount + " abnormal");
            if (ui)
            {
                RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                new Application(); var updateService = new UpdateTests.Service(); var installer = new Installer(computer, updateService);
                Check(installer.Find<TabControl>("MainTabs").SelectedIndex == 0, "Automatic tab is not the default");
                Check(installer.Checks.Values.All(c => c.IsChecked != true), "Manual packages were preselected");
                Check(!installer.Find<Button>("InstallButton").IsEnabled, "Install enabled before a valid scan");
                Check(installer.Groups.Count == 6 && installer.Drivers.Count(d => d.Brand == "沁恒 WCH") == 4, "Brand grouping is incorrect");
                Check(installer.Window.Title.Contains(version["version"]) && installer.Window.Title.Contains(version["releaseDate"]), "Window title lacks version or update date");
                Check(Convert.ToString(installer.Find<Button>("GithubButton").Tag) == Catalog.RepositoryUrl, "GitHub project link is incorrect");
                installer.ApplyScan(new ScanResult { Devices = new[] { Device("test-missing", get("cp210x"), 28) } });
                Check(installer.Find<Button>("InstallButton").IsEnabled, "Matching missing driver does not enable automatic install");
                installer.ApplyScan(new ScanResult { Devices = new[] { Device("test-healthy", get("cp210x"), 0) } });
                Check(!installer.Find<Button>("InstallButton").IsEnabled, "Healthy result enables automatic install");
                installer.SelectManualIds("cp210x,wchmulti"); Check(installer.Checks.Values.Count(c => c.IsChecked == true) == 2 && installer.Find<Button>("InstallButton").IsEnabled, "Manual checkboxes or elevation selection transfer failed");
                rejected = false; try { installer.SelectManualIds("invalid-package"); } catch (ArgumentException) { rejected = true; } Check(rejected, "Invalid selection ID was accepted");
                foreach (var checkbox in installer.Checks.Values) checkbox.IsChecked = false;
                Check(!installer.Find<Button>("InstallButton").IsEnabled, "Empty manual selection enables installation");
                installer.Find<TabControl>("MainTabs").SelectedIndex = 0; installer.ApplyScan(live);
                bool autoRendered = Render(installer, Path.ChangeExtension(reportPath, ".png"));
                installer.Find<TabControl>("MainTabs").SelectedIndex = 1;
                bool manualRendered = Render(installer, Path.Combine(Path.GetDirectoryName(reportPath), Path.GetFileNameWithoutExtension(reportPath) + "-manual.png"));
                Check(installer.Checks.Values.All(c => c.ActualHeight > 0 && c.ActualWidth > 0), "Manual packages require an extra expand action");
                var scroller = installer.Find<ScrollViewer>("ManualScroller");
                Check(scroller.ExtentHeight <= scroller.ViewportHeight + 1, "Manual packages do not all fit the default window");
                report.AppendLine("Manual layout: all nine package checkboxes fit without expansion or scrolling; extent=" + scroller.ExtentHeight.ToString("F1") + ", viewport=" + scroller.ViewportHeight.ToString("F1"));
                UpdateTests.VerifyUi(installer, updateService, report, reportPath);
                installer.Window.Close();
                report.AppendLine("UI: automatic default tab, empty manual defaults, six flat brand groups, all driver names/versions visible, checkbox transfer, state-based install button, title/date and GitHub link passed");
                report.AppendLine(autoRendered && manualRendered ? "PNG previews: generated" : "PNG previews: unavailable in this graphics session (even the independent solid-color rendering probe returned no pixels). Layout and control checks above completed.");
            }
            report.AppendLine("No real driver installation was executed by these checks.");
            File.WriteAllText(reportPath, report.ToString(), Encoding.UTF8); return 0;
        }
        finally
        {
            string prefix = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "USBSerialDriverSetup-verify-")); string resolved = Path.GetFullPath(root);
            if (resolved.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && Directory.Exists(resolved)) Directory.Delete(resolved, true);
        }
    }
    private static bool Render(Installer installer, string path)
    {
        return RenderWindow(installer.Window, path);
    }
    internal static bool RenderWindow(Window window, string path)
    {
        var content = (FrameworkElement)window.Content;
        // Render an independent visual tree so a hidden test process cannot
        // inherit the native window's hidden visibility state.
        window.Content = null;
        if (!content.Resources.MergedDictionaries.Contains(window.Resources)) content.Resources.MergedDictionaries.Add(window.Resources);
        System.Windows.Documents.TextElement.SetFontFamily(content, window.FontFamily);
        System.Windows.Documents.TextElement.SetFontSize(content, window.FontSize);
        int width = (int)window.Width - 16, height = (int)window.Height - 39;
        var sourceParameters = new System.Windows.Interop.HwndSourceParameters("DriverInstallerPreview") {
            Width = width, Height = height, PositionX = -16000, PositionY = -16000,
            WindowStyle = unchecked((int)0x90000000), ExtendedWindowStyle = 0x08000080
        };
        try
        {
        using (var source = new System.Windows.Interop.HwndSource(sourceParameters))
        {
        try
        {
        source.RootVisual = content;
        content.Measure(new Size(width, height)); content.Arrange(new Rect(0, 0, width, height)); content.UpdateLayout();
        content.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(delegate { }));
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
        timer.Start(); System.Windows.Threading.Dispatcher.PushFrame(frame);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(content);
        var pixels = new byte[width * height * 4]; bitmap.CopyPixels(pixels, width * 4, 0);
        if (pixels.Count(p => p != 0) <= 100000)
        {
            var probe = new DrawingVisual(); using (var dc = probe.RenderOpen()) dc.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 32, 32));
            var test = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32); test.Render(probe);
            var probePixels = new byte[32 * 32 * 4]; test.CopyPixels(probePixels, 128, 0);
            if (probePixels.All(p => p == 0))
            {
                // Do not mislabel an old file as the new preview on a display-less session.
                if (File.Exists(path)) File.Delete(path);
                return false;
            }
            throw new InvalidOperationException("UI preview was blank: " + Path.GetFileName(path) + "; visible=" + content.IsVisible + "; drawing probe bytes=" + probePixels.Count(p => p != 0) + "; bounds=" + VisualTreeHelper.GetDescendantBounds(content));
        }
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using (var stream = File.Create(path)) png.Save(stream);
        return true;
        }
        finally { source.RootVisual = null; }
        }
        }
        finally { window.Content = content; }
    }
}
