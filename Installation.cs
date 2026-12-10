using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

internal interface IInstallationBackend
{
    ScanResult Scan();
    bool Stage(Driver package, bool automatic);
    bool InstallDevice(DetectedDevice device);
    void WaitForEnumeration();
}

internal sealed class InstallationResult
{
    public int Packages;
    public bool NeedsReboot;
    public ScanResult After;
    public bool VerificationPending;
    public int VerificationScans;
    public string[] UnconfirmedDevices = new string[0];
    public List<string> Errors = new List<string>();
}

internal static class InstallationEngine
{
    internal const int ConfirmationLimit = 20;
    internal static InstallationResult Run(IInstallationBackend backend, bool automatic, Driver[] selected, Action<string> progress)
    {
        // Automatic plans are built from a fresh, successful scan after elevation.
        var before = backend.Scan();
        Driver[] packages = automatic ? before.MissingPackages : selected;
        var result = new InstallationResult { Packages = packages.Length };
        if (packages.Length == 0) { result.After = before; return result; }
        var staged = new HashSet<string>(StringComparer.Ordinal);
        foreach (var package in packages)
        {
            progress("正在" + (automatic ? "准备 " : "安装 ") + package.Name);
            try { result.NeedsReboot |= backend.Stage(package, automatic); staged.Add(package.Id); }
            catch (Exception ex) { result.Errors.Add(package.Name + "：" + ex.Message); }
        }
        if (automatic)
        {
            var attempted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // A bus driver can expose new serial child devices. Only process missing
            // devices belonging to the packages chosen by the original fresh scan.
            for (int pass = 0; pass < 3 && staged.Count > 0; pass++)
            {
                backend.WaitForEnumeration();
                var missing = backend.Scan().Devices.Where(d => d.NeedsInstall && staged.Contains(d.Package.Id) && !attempted.Contains(d.InstanceId)).ToArray();
                if (missing.Length == 0) break;
                foreach (var device in missing)
                {
                    attempted.Add(device.InstanceId); progress("正在安装 " + device.Name);
                    try { result.NeedsReboot |= backend.InstallDevice(device); }
                    catch (Exception ex) { result.Errors.Add(device.Name + "：" + ex.Message); }
                }
            }
        }
        ConfirmDeviceState(backend, packages, before, result, progress);
        return result;
    }

    internal static void ConfirmDeviceState(IInstallationBackend backend, Driver[] packages, ScanResult before, InstallationResult result, Action<string> progress)
    {
        var packageIds = new HashSet<string>(packages.Select(d => d.Id), StringComparer.Ordinal);
        var expected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var device in before.Devices.Where(d => d.Package != null && packageIds.Contains(d.Package.Id)))
            expected[device.InstanceId] = device.Name;
        string previous = null;
        int stable = 0;
        bool scanFailed = false;
        result.After = before;
        // Wait at least 2.4 seconds and require three matching healthy snapshots.
        // Non-healthy or absent targets get the whole bounded 12-second window.
        // Only read device state here: do not reinstall, restart or disable devices.
        for (int poll = 1; poll <= ConfirmationLimit; poll++)
        {
            progress("等待设备就绪，正在自动复检（" + poll + "/" + ConfirmationLimit + "）…");
            backend.WaitForEnumeration();
            result.VerificationScans = poll;
            ScanResult snapshot;
            try { snapshot = backend.Scan(); }
            catch
            {
                scanFailed = true; previous = null; stable = 0;
                continue;
            }
            scanFailed = false; result.After = snapshot;
            var targets = snapshot.Devices.Where(d => expected.ContainsKey(d.InstanceId) || (d.Package != null && packageIds.Contains(d.Package.Id))).ToArray();
            foreach (var device in targets) expected[device.InstanceId] = device.Name;
            var present = new HashSet<string>(targets.Select(d => d.InstanceId), StringComparer.OrdinalIgnoreCase);
            result.UnconfirmedDevices = expected.Where(d => !present.Contains(d.Key)).Select(d => d.Value).ToArray();
            string state = string.Join("\n", targets.OrderBy(d => d.InstanceId, StringComparer.OrdinalIgnoreCase)
                .Select(d => d.InstanceId + "|" + d.ProblemCode + "|" + d.DriverVersion + "|" + d.Service));
            stable = state == previous ? stable + 1 : 1; previous = state;
            bool healthy = targets.All(d => d.ProblemCode == 0) && result.UnconfirmedDevices.Length == 0;
            if (poll >= 4 && stable >= 3 && healthy) { result.VerificationPending = false; return; }
        }
        // A lasting error stays visible as an error. Changing state, a failed final
        // read or a disappeared device remains unconfirmed, never a false success.
        result.VerificationPending = scanFailed || stable < 3 || result.UnconfirmedDevices.Length > 0;
    }
}

internal sealed class WindowsInstallationBackend : IInstallationBackend
{
    private readonly Computer computer;
    private readonly Driver[] catalog;
    private readonly string payload, run;
    private readonly Action<string> log;
    internal WindowsInstallationBackend(Computer computer, Driver[] catalog, string payload, string run, Action<string> log)
    { this.computer = computer; this.catalog = catalog; this.payload = payload; this.run = run; this.log = log; }
    public ScanResult Scan() { return DeviceScanner.Scan(computer, catalog); }
    public void WaitForEnumeration() { System.Threading.Thread.Sleep(600); }
    public bool InstallDevice(DetectedDevice device)
    {
        log("Install only missing device: " + device.InstanceId + " | " + device.Package.Id);
        return DeviceScanner.InstallMissingDevice(device.InstanceId, device.Package, computer);
    }
    public bool Stage(Driver driver, bool automatic)
    {
        if (!IsAdministrator()) throw new InvalidOperationException("安装需要管理员权限。");
        if (!computer.Supports(driver)) throw new InvalidOperationException("此驱动不支持当前系统架构。");
        var files = driver.FilesFor(computer);
        if (driver.Id == "pl2303")
        {
            // The vendor package handles chip revisions and may service other
            // matching Prolific devices. This is disclosed in the package card.
            string resultFile = Path.Combine(run, "prolific-setup.log");
            int exit = Execute(Path.Combine(payload, files[0]), "/s /Clone_wait /f1" + Quote(Path.Combine(payload, files[1])) + " /f2" + Quote(resultFile));
            if (exit != 0 && exit != 3010) throw new IOException("原厂程序返回 " + exit);
            string report = File.Exists(resultFile) ? File.ReadAllText(resultFile, Encoding.Default) : "";
            log(report);
            if (!Regex.IsMatch(report, @"(?ims)^\[ResponseResult\]\s*^ResultCode\s*=\s*0\s*$")) throw new IOException("原厂程序未报告成功，请查看日志；已有安装时可运行保留的原厂向导。");
            return exit == 3010;
        }
        bool reboot = false;
        foreach (string file in files)
        {
            // Staging alone does not request an update on all matching devices.
            // DiInstallDevice subsequently targets only missing device instances.
            int exit = Execute(SystemTool("pnputil.exe"), "/add-driver " + Quote(Path.Combine(payload, file)) + (automatic ? "" : " /install"));
            if (exit == 3010) reboot = true;
            else if (exit != 0) throw new IOException("Windows 驱动安装返回 " + exit + "，请查看日志。");
        }
        return reboot;
    }
    private int Execute(string file, string args)
    {
        log("Run: " + file + " " + args); var output = new StringBuilder();
        using (var process = new Process())
        {
            var encoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            process.StartInfo = new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(file), StandardOutputEncoding = encoding, StandardErrorEncoding = encoding };
            DataReceivedEventHandler capture = delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
            process.OutputDataReceived += capture; process.ErrorDataReceived += capture;
            process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine(); process.WaitForExit();
            log(output.ToString()); log("Exit code: " + process.ExitCode); return process.ExitCode;
        }
    }
    internal static string Quote(string value) { return "\"" + value + "\""; }
    internal static bool IsAdministrator() { using (var identity = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator); }
    internal static string SystemTool(string file) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess ? "Sysnative" : "System32", file); }
    internal static string CreateRunDirectory()
    {
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "USBSerialDriverSetup");
        Directory.CreateDirectory(root);
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) throw new IOException("驱动缓存目录不能是目录链接。");
        var acl = new DirectorySecurity(); acl.SetAccessRuleProtection(true, false);
        foreach (var account in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinUsersSid })
            acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(account, null), account == WellKnownSidType.BuiltinUsersSid ? FileSystemRights.ReadAndExecute : FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(root).SetAccessControl(acl);
        string run = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(run); return run;
    }
}
