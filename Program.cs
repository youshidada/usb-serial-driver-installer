using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

[assembly: AssemblyTitle("USB 串口驱动安装器")]
[assembly: AssemblyDescription("USB 串口驱动离线安装包，支持选择型号及自动匹配系统架构")]
[assembly: AssemblyProduct("USB 串口驱动安装器")]

internal sealed class Driver
{
    public string Id, Name, Description, Version, Badge, Color;
    public string[] Files;
    public bool Arm64 = true;
    public CheckBox Check;
    public TextBlock State;
}

internal sealed class Computer
{
    public string Architecture, Name, Detail;
    public uint Build;
    public bool Supported { get { return Build >= 17134 && new[] { "x86", "x64", "ARM64" }.Contains(Architecture); } }
    public bool Supports(Driver driver) { return Supported && (Architecture != "ARM64" || driver.Arm64); }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OsVersion
    {
        public uint Size, Major, Minor, Build, Platform;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string ServicePack;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemInfo
    {
        public ushort Architecture, Reserved;
        public uint PageSize;
        public IntPtr Minimum, Maximum;
        public UIntPtr Mask;
        public uint ProcessorCount, ProcessorType, AllocationGranularity;
        public ushort Level, Revision;
    }
    [DllImport("ntdll.dll", CharSet = CharSet.Unicode)] private static extern int RtlGetVersion(ref OsVersion info);
    [DllImport("kernel32.dll")] private static extern void GetNativeSystemInfo(out SystemInfo info);

    public static Computer Detect()
    {
        var os = new OsVersion(); os.Size = (uint)Marshal.SizeOf(os);
        if (RtlGetVersion(ref os) != 0) throw new InvalidOperationException("无法识别 Windows 版本。");
        SystemInfo native; GetNativeSystemInfo(out native);
        string arch = native.Architecture == 9 ? "x64" : native.Architecture == 0 ? "x86" : native.Architecture == 12 ? "ARM64" : "其他架构";
        string name = os.Major >= 10 ? (os.Build >= 22000 ? "Windows 11" : "Windows 10") : "Windows " + os.Major + "." + os.Minor;
        string product = Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName", ""));
        if (product.IndexOf("Server", StringComparison.OrdinalIgnoreCase) >= 0) name = product;
        string cpu = Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "")).Trim();
        return new Computer { Architecture = arch, Build = os.Build, Name = name, Detail = arch + (arch == "x86" ? " · 32 位" : " · 64 位") + " · 内部版本 " + os.Build + (cpu.Length > 0 ? "\n" + cpu : "") };
    }
}

internal static class Bundle
{
    public static Stream Resource(string name)
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (stream == null) throw new InvalidDataException("安装包缺少资源：" + name);
        return stream;
    }

    public static int Extract(string destination)
    {
        if (Directory.Exists(destination) && Directory.EnumerateFileSystemEntries(destination).Any())
            throw new IOException("解压目标必须是空目录。");
        Directory.CreateDirectory(destination);
        string root = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using (var reader = new StreamReader(Resource("payload.sha256"), Encoding.UTF8))
        {
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                if (!Regex.IsMatch(line, @"^[0-9a-fA-F]{64}  .+")) throw new InvalidDataException("文件校验清单无效。");
                hashes.Add(line.Substring(66), line.Substring(0, 64));
            }
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var zip = new ZipArchive(Resource("payload.zip"), ZipArchiveMode.Read))
        {
            foreach (var entry in zip.Entries)
            {
                string key = entry.FullName.Replace('\\', '/');
                string expected;
                if (!hashes.TryGetValue(key, out expected) || !seen.Add(key)) throw new InvalidDataException("安装包包含未登记或重复的文件。");
                string target = Path.GetFullPath(Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar)));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("文件路径无效。");
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                using (var input = entry.Open())
                using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None)) input.CopyTo(output);
                using (var sha = SHA256.Create())
                using (var input = File.OpenRead(target))
                {
                    string actual = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
                    if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("文件完整性校验失败：" + key);
                }
            }
        }
        if (seen.Count != hashes.Count || seen.Count == 0) throw new InvalidDataException("安装包文件不完整。");
        foreach (var driver in Installer.CreateDrivers())
            foreach (string file in driver.Files)
                if (!File.Exists(Path.Combine(root, file))) throw new InvalidDataException("缺少驱动安装入口：" + file);
        return seen.Count;
    }
}

internal sealed class Installer
{
    internal readonly Window Window;
    internal readonly Computer Computer;
    internal readonly Driver[] Drivers;
    private bool busy;
    private string logPath;

    public static Driver[] CreateDrivers()
    {
        return new[] {
            new Driver { Id="cp210x", Name="CP210x", Description="Silicon Labs · CP2102 / CP2104 等", Version="11.5.0.417", Badge="CP", Color="#E4EDFF", Files=new[]{@"01_CP210x\silabser.inf"} },
            new Driver { Id="ch340", Name="CH340 / CH341", Description="沁恒 WCH · 常用 USB 转串口芯片", Version="3.9.2024.09", Badge="CH", Color="#DCF3ED", Files=new[]{@"02_CH340_CH341\WIN 1X\CH341SER.INF"} },
            new Driver { Id="ftdi", Name="FTDI", Description="FT232 / FT2232 / FT4232 · 总线及串口", Version="2.12.36.20", Badge="FT", Color="#ECE6FC", Arm64=false, Files=new[]{@"03_FTDI\ftdibus.inf", @"03_FTDI\ftdiport.inf"} },
            new Driver { Id="ch343", Name="CH343 / CH910x", Description="沁恒 WCH · CH342 / CH343 / CH9102 等", Version="2.1.2025.08", Badge="CH", Color="#E0F1F8", Files=new[]{@"04_CH343_CH910x\Driver\WIN 1X\CH343SER.INF"} },
            new Driver { Id="pl2303", Name="PL2303 / PL23xx", Description="Prolific · 原厂安装程序（自动安装）", Version="4.5.0.0", Badge="PL", Color="#FFF0DA", Files=new[]{@"05_PL2303\PL23XX-M_LogoDriver_Setup_4500_20250808.exe", @"05_PL2303\setup.iss"} }
        };
    }

    internal T Find<T>(string name) where T : class { return (T)Window.FindName(name); }
    internal static Brush Brush(string color) { return (Brush)new BrushConverter().ConvertFromString(color); }
    internal static bool IsAdministrator() { using (var identity = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator); }
    internal static string SystemTool(string file)
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess ? "Sysnative" : "System32", file);
    }

    internal Installer(Computer computer)
    {
        Computer = computer; Drivers = CreateDrivers();
        using (var xaml = Bundle.Resource("Installer.xaml")) Window = (Window)XamlReader.Load(xaml);
        using (var icon = Bundle.Resource("app.ico")) Window.Icon = BitmapFrame.Create(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        // Fit the usable desktop at 100%, 150% and 200% display scaling.
        Window.Width = Math.Min(Window.Width, SystemParameters.WorkArea.Width);
        Window.Height = Math.Min(Window.Height, SystemParameters.WorkArea.Height);
        Window.MinWidth = Math.Min(Window.MinWidth, Window.Width);
        Window.MinHeight = Math.Min(Window.MinHeight, Window.Height);
        Find<TextBlock>("SystemName").Text = computer.Name;
        Find<TextBlock>("SystemDetail").Text = computer.Detail.Split('\n')[0];
        Find<TextBlock>("SystemDetail").ToolTip = computer.Detail;
        Find<TextBlock>("VersionText").Text = "离线安装 · v" + Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        int available = Drivers.Count(computer.Supports);
        Find<TextBlock>("Compatibility").Text = computer.Supported ? "✓ 已匹配 " + computer.Architecture + " · " + available + " 项驱动可安装 · 文件已内置，无需下载" : "需要 Windows 10 1803 或更新版本，以及 x86 / x64 / ARM64 处理器。";
        foreach (var driver in Drivers) AddCard(driver);
        Find<Button>("SelectAllButton").Click += delegate { bool all = Drivers.Where(computer.Supports).All(d => d.Check.IsChecked == true); foreach (var d in Drivers.Where(computer.Supports)) d.Check.IsChecked = !all; };
        Find<Button>("InstallButton").Click += async delegate { await StartInstall(); };
        Find<Button>("DeviceManagerButton").Click += delegate { TryOpen(SystemTool("mmc.exe"), "\"" + SystemTool("devmgmt.msc") + "\""); };
        Find<Button>("LogButton").Click += delegate { if (logPath != null) TryOpen(SystemTool("notepad.exe"), Quote(logPath)); };
        Window.Closing += delegate(object sender, CancelEventArgs e) { if (busy) { e.Cancel = true; Find<TextBlock>("StatusDetail").Text = "正在安装驱动，请等待当前安装完成后再关闭窗口。"; } };
        UpdateSelection();
    }

    private void AddCard(Driver driver)
    {
        var check = new CheckBox { Style = (Style)Window.FindResource("DriverCard"), IsEnabled = Computer.Supports(driver) };
        driver.Check = check;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(41) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var badge = new Border { Width = 30, Height = 30, Background = Brush(driver.Color), CornerRadius = new CornerRadius(7), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        badge.Child = new TextBlock { Text = driver.Badge, FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Brush("#456189"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(badge);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        labels.Children.Add(new TextBlock { Text = driver.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brush("#17263F") });
        labels.Children.Add(new TextBlock { Text = driver.Description, FontSize = 11, Foreground = Brush("#7A879B"), Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(labels, 1); grid.Children.Add(labels);
        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        right.Children.Add(new TextBlock { Text = "v" + driver.Version, FontSize = 11, Foreground = Brush("#536580"), HorizontalAlignment = HorizontalAlignment.Right });
        driver.State = new TextBlock { Text = Computer.Supports(driver) ? "待安装" : "当前系统不适用", FontSize = 10.5, Foreground = Brush("#8491A5"), Margin = new Thickness(0, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        right.Children.Add(driver.State); Grid.SetColumn(right, 2); grid.Children.Add(right);
        check.Content = grid;
        check.Checked += delegate { UpdateSelection(); }; check.Unchecked += delegate { UpdateSelection(); };
        Find<StackPanel>("DriverList").Children.Add(check);
        check.IsChecked = Computer.Supports(driver);
    }

    internal void UpdateSelection()
    {
        int count = Drivers.Count(d => d.Check != null && d.Check.IsChecked == true);
        Find<TextBlock>("SelectionCount").Text = "已选择 " + count + " 项驱动";
        Find<Button>("InstallButton").IsEnabled = !busy && count > 0 && Computer.Supported;
    }

    private static string Quote(string text) { return "\"" + text + "\""; }
    private void TryOpen(string path, string arguments)
    {
        try { Process.Start(new ProcessStartInfo(path, arguments) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(Window, ex.Message, "无法打开", MessageBoxButton.OK, MessageBoxImage.Information); }
    }

    internal void SelectIds(string value)
    {
        var ids = new HashSet<string>(value.Split(','), StringComparer.Ordinal);
        if (ids.Count == 0 || ids.Any(id => !Drivers.Any(d => d.Id == id && Computer.Supports(d)))) throw new ArgumentException("所选驱动不适用于此电脑。");
        foreach (var driver in Drivers) driver.Check.IsChecked = ids.Contains(driver.Id);
    }

    internal async Task StartInstall()
    {
        if (busy) return;
        var selected = Drivers.Where(d => d.Check.IsChecked == true && Computer.Supports(d)).ToArray();
        if (selected.Length == 0) return;
        if (!IsAdministrator())
        {
            try
            {
                // Pass only package IDs; the elevated process extracts its own embedded files.
                Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--install " + string.Join(",", selected.Select(d => d.Id))) { Verb = "runas", UseShellExecute = true });
                Window.Close();
            }
            catch (Win32Exception ex) { Find<TextBlock>("StatusDetail").Text = ex.NativeErrorCode == 1223 ? "已取消管理员授权。准备好后可再次点击安装。" : ex.Message; }
            return;
        }
        busy = true; UpdateSelection();
        Find<Button>("SelectAllButton").IsEnabled = false;
        foreach (var d in Drivers) { d.Check.IsEnabled = false; d.State.Text = selected.Contains(d) ? "等待安装" : Computer.Supports(d) ? "已跳过" : "当前系统不适用"; }
        Find<ProgressBar>("Progress").IsIndeterminate = true;
        int failures = 0; bool reboot = false;
        try
        {
            SetStatus("正在准备安装", "正在解压并校验内置驱动文件…");
            string run = CreateRunDirectory();
            logPath = Path.Combine(run, "install.log");
            Log(Computer.Name + " | " + Computer.Detail.Replace("\n", " | ") + " | Selected: " + string.Join(",", selected.Select(d => d.Id)));
            Find<Button>("LogButton").Visibility = Visibility.Visible;
            string payload = Path.Combine(run, "Drivers");
            int count = await Task.Run(() => Bundle.Extract(payload));
            Log("Verified files: " + count);
            Find<ProgressBar>("Progress").IsIndeterminate = false;
            int done = 0;
            foreach (var driver in selected)
            {
                SetStatus("正在安装 " + (done + 1) + " / " + selected.Length, driver.Name + " · 请稍候");
                driver.State.Text = "正在安装…"; driver.State.Foreground = Brush("#3669F6");
                try
                {
                    bool needsReboot = await Task.Run(() => InstallDriver(driver, payload, run));
                    reboot |= needsReboot;
                    driver.State.Text = needsReboot ? "已完成 · 需重启" : "已添加 / 已存在";
                    driver.State.Foreground = Brush("#25836E");
                }
                catch (Exception ex)
                {
                    failures++; driver.State.Text = "未完成 · 查看日志"; driver.State.Foreground = Brush("#D36B42"); Log(driver.Name + ": " + ex.Message);
                }
                done++; Find<ProgressBar>("Progress").Value = 100.0 * done / selected.Length;
            }
            SetStatus(failures == 0 ? "所选驱动已处理完成" : "部分驱动未完成", (failures == 0 ? "已完成 " + selected.Length + " 项驱动。" : "已完成 " + (selected.Length - failures) + " 项，未完成 " + failures + " 项，请查看日志。") + (reboot ? "请保存工作后重启电脑。" : "重新插拔设备后查看 COM 端口。") + " 驱动包已添加不代表实机已连接或匹配。");
            Log("Completed. Failed=" + failures + "; RebootRequired=" + reboot);
        }
        catch (Exception ex)
        {
            SetStatus("安装未完成", ex.Message + " 请查看日志后重试。");
            try { Log(ex.ToString()); } catch { }
            foreach (var driver in selected.Where(d => d.State.Text == "等待安装")) driver.State.Text = "未安装";
        }
        finally
        {
            busy = false; Find<ProgressBar>("Progress").IsIndeterminate = false;
            Find<Button>("SelectAllButton").IsEnabled = true;
            foreach (var driver in Drivers) driver.Check.IsEnabled = Computer.Supports(driver);
            UpdateSelection(); Find<Button>("InstallButton").Content = "再次安装所选驱动   →";
        }
    }

    private void SetStatus(string title, string detail) { Find<TextBlock>("StatusTitle").Text = title; Find<TextBlock>("StatusDetail").Text = detail; }
    private void Log(string text) { if (logPath != null) File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + Environment.NewLine, Encoding.UTF8); }

    private static string CreateRunDirectory()
    {
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "USBSerialDriverSetup");
        Directory.CreateDirectory(root);
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) throw new IOException("驱动缓存目录不能是目录链接。");
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true, false);
        foreach (var account in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinUsersSid })
            acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(account, null), account == WellKnownSidType.BuiltinUsersSid ? FileSystemRights.ReadAndExecute : FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(root).SetAccessControl(acl);
        string run = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(run); return run;
    }

    private bool InstallDriver(Driver driver, string payload, string run)
    {
        bool reboot = false;
        if (driver.Id == "pl2303")
        {
            string resultFile = Path.Combine(run, "prolific-setup.log");
            int result = RunProcess(Path.Combine(payload, driver.Files[0]), "/s /Clone_wait /f1" + Quote(Path.Combine(payload, driver.Files[1])) + " /f2" + Quote(resultFile));
            if (result != 0 && result != 3010) throw new IOException("Prolific 安装程序返回：" + result);
            string report = File.Exists(resultFile) ? File.ReadAllText(resultFile, Encoding.Default) : "";
            Log("Prolific silent result:\n" + report);
            if (!Regex.IsMatch(report, @"(?ims)^\[ResponseResult\]\s*^ResultCode\s*=\s*0\s*$"))
                throw new IOException("Prolific 未报告安装成功；可能已有安装或当前芯片不受支持。可在本次 Drivers\05_PL2303 目录运行原厂向导。");
            return result == 3010;
        }
        foreach (string file in driver.Files)
        {
            int result = RunProcess(SystemTool("pnputil.exe"), "/add-driver " + Quote(Path.Combine(payload, file)) + " /install");
            if (result == 3010) reboot = true;
            else if (result != 0) throw new IOException("Windows 驱动安装返回：" + result + "。详细原因见日志。");
        }
        return reboot;
    }

    private int RunProcess(string file, string arguments)
    {
        Log("Run: " + file + " " + arguments);
        var output = new StringBuilder();
        using (var process = new Process())
        {
            process.StartInfo = new ProcessStartInfo(file, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(file), StandardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage), StandardErrorEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage) };
            DataReceivedEventHandler capture = delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
            process.OutputDataReceived += capture; process.ErrorDataReceived += capture;
            process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine(); process.WaitForExit();
            Log(output.ToString()); Log("Exit code: " + process.ExitCode); return process.ExitCode;
        }
    }
}

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            if (args.Length == 2 && (args[0] == "--verify" || args[0] == "--self-test")) return Verify(args[1], args[0] == "--self-test");
            if (args.Length != 0 && !(args.Length == 2 && args[0] == "--install")) throw new ArgumentException("无效的启动参数。");
            var app = new Application(); var installer = new Installer(Computer.Detect());
            if (args.Length == 2)
            {
                if (!Installer.IsAdministrator()) throw new InvalidOperationException("安装过程需要管理员权限，请打开安装器并点击一键安装。");
                installer.SelectIds(args[1]); installer.Window.ContentRendered += async delegate { await installer.StartInstall(); };
            }
            app.Run(installer.Window); return 0;
        }
        catch (Exception ex)
        {
            if (args.Length == 2 && args[0].StartsWith("--") && args[0] != "--install") File.WriteAllText(args[1], "FAIL\r\n" + ex, Encoding.UTF8);
            else MessageBox.Show(ex.Message, "USB 串口驱动安装器", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }

    // Exercises the shipped EXE without elevation or changing any device drivers.
    private static int Verify(string reportPath, bool ui)
    {
        string root = Path.Combine(Path.GetTempPath(), "USBSerialDriverSetup-verify-" + Guid.NewGuid().ToString("N"));
        try
        {
            int count = Bundle.Extract(root); var computer = Computer.Detect();
            var report = new StringBuilder("PASS\r\nVersion: " + Assembly.GetExecutingAssembly().GetName().Version.ToString(3) + "\r\nVerified files: " + count + "\r\nSystem: " + computer.Name + " " + computer.Architecture + " build " + computer.Build + "\r\n");
            foreach (string arch in new[] { "x86", "x64", "ARM64" })
            {
                var simulated = new Computer { Architecture = arch, Build = 22000 };
                int available = Installer.CreateDrivers().Count(simulated.Supports);
                if (available != (arch == "ARM64" ? 4 : 5)) throw new Exception("Architecture matching failed: " + arch);
                report.AppendLine(arch + " compatible packages: " + available);
            }
            if (new Computer { Architecture = "x64", Build = 7601 }.Supported) throw new Exception("Unsupported OS was accepted");
            if (ui)
            {
                new Application(); var installer = new Installer(computer);
                int expected = installer.Drivers.Count(computer.Supports);
                if (installer.Drivers.Count(d => d.Check.IsChecked == true) != expected) throw new Exception("Default selection failed");
                foreach (var d in installer.Drivers) d.Check.IsChecked = false;
                if (installer.Find<Button>("InstallButton").IsEnabled) throw new Exception("Empty selection enables install");
                var first = installer.Drivers.First(computer.Supports); first.Check.IsChecked = true;
                if (!installer.Find<Button>("InstallButton").IsEnabled || !installer.Find<TextBlock>("SelectionCount").Text.Contains("1")) throw new Exception("Checkbox selection failed");
                installer.SelectIds(first.Id);
                if (installer.Drivers.Count(d => d.Check.IsChecked == true) != 1) throw new Exception("Selection transfer failed");
                bool rejected = false; try { installer.SelectIds("invalid-package"); } catch (ArgumentException) { rejected = true; }
                if (!rejected) throw new Exception("Unknown selection accepted");
                foreach (var d in installer.Drivers) d.Check.IsChecked = computer.Supports(d);
                // Render the real WPF window offscreen, with the same templates and controls.
                var content = (FrameworkElement)installer.Window.Content;
                int width = (int)installer.Window.Width - 16, height = (int)installer.Window.Height - 39;
                content.Measure(new Size(width, height)); content.Arrange(new Rect(0, 0, width, height)); content.UpdateLayout();
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(content);
                var pixels = new byte[width * height * 4]; bitmap.CopyPixels(pixels, width * 4, 0);
                if (pixels.Count(p => p != 0) < 100000) throw new Exception("UI rendering was blank");
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
                using (var output = File.Create(Path.ChangeExtension(reportPath, ".png"))) png.Save(output);
                report.AppendLine("UI: default selection, deselection, disabled empty selection, selection transfer and rendering passed");
                installer.Window.Close();
            }
            report.AppendLine("No driver installation was executed.");
            File.WriteAllText(reportPath, report.ToString(), Encoding.UTF8); return 0;
        }
        finally
        {
            string expectedPrefix = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "USBSerialDriverSetup-verify-"));
            string resolved = Path.GetFullPath(root);
            if (resolved.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase) && Directory.Exists(resolved)) Directory.Delete(resolved, true);
        }
    }
}
