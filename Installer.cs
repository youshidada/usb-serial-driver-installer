using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed partial class Installer
{
    internal readonly Window Window;
    internal readonly Computer Computer;
    internal readonly Driver[] Drivers;
    internal readonly Dictionary<string, CheckBox> Checks = new Dictionary<string, CheckBox>();
    internal readonly Dictionary<string, Border> Groups = new Dictionary<string, Border>();
    internal ScanResult Scan;
    private bool scanning, installing;
    private string logPath;
    internal T Find<T>(string name) where T : class { return (T)Window.FindName(name); }
    internal static Brush Color(string value) { return (Brush)new BrushConverter().ConvertFromString(value); }
    private bool Automatic { get { return Find<TabControl>("MainTabs").SelectedIndex == 0; } }

    internal Installer(Computer computer, IUpdateService updates = null)
    {
        Computer = computer; Drivers = Catalog.Load();
        using (var xaml = Bundle.Resource("Installer.xaml")) Window = (Window)XamlReader.Load(xaml);
        using (var icon = Bundle.Resource("app.ico")) Window.Icon = BitmapFrame.Create(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Window.Width = Math.Min(Window.Width, SystemParameters.WorkArea.Width); Window.Height = Math.Min(Window.Height, SystemParameters.WorkArea.Height);
        Window.MinWidth = Math.Min(Window.MinWidth, Window.Width); Window.MinHeight = Math.Min(Window.MinHeight, Window.Height);
        var version = Catalog.VersionInfo();
        Window.Title = "USB 串口驱动安装器 v" + version["version"] + " · 更新 " + version["releaseDate"] + (version.ContainsKey("channel") && version["channel"] == "preview" ? " · 测试版" : "");
        Find<TextBlock>("VersionText").Text = "v" + version["version"] + " · 更新 " + version["releaseDate"];
        Find<TextBlock>("SystemName").Text = computer.Name;
        Find<TextBlock>("SystemDetail").Text = computer.Detail.Split('\n')[0]; Find<TextBlock>("SystemDetail").ToolTip = computer.Detail;
        var brands = Drivers.GroupBy(d => d.Brand).ToArray();
        var brandList = Find<StackPanel>("BrandList");
        var wch = brands.Single(b => b.Key == "沁恒 WCH");
        AddBrand(wch.Key, wch.ToArray(), brandList, true);
        var others = new UniformGrid { Columns = 3, Margin = new Thickness(-3, 0, -3, 0) }; brandList.Children.Add(others);
        foreach (var brand in brands.Where(b => b.Key != wch.Key)) AddBrand(brand.Key, brand.ToArray(), others, false);
        Find<Button>("ScanButton").Click += async delegate { await RefreshScan(); };
        Find<Button>("InstallButton").Click += async delegate { await StartInstall(); };
        Find<Button>("SelectAllButton").Click += delegate
        {
            bool all = Drivers.Where(computer.Supports).All(d => Checks[d.Id].IsChecked == true);
            foreach (var d in Drivers.Where(computer.Supports)) Checks[d.Id].IsChecked = !all;
        };
        Find<TabControl>("MainTabs").SelectionChanged += delegate { UpdateControls(); };
        Find<Button>("GithubButton").Tag = Catalog.RepositoryUrl;
        Find<Button>("GithubButton").Click += delegate { Open(Catalog.RepositoryUrl, ""); };
        InitializeUpdates(updates);
        Find<Button>("DeviceManagerButton").Click += delegate { Open(WindowsInstallationBackend.SystemTool("mmc.exe"), WindowsInstallationBackend.Quote(WindowsInstallationBackend.SystemTool("devmgmt.msc"))); };
        Find<Button>("LogButton").Click += delegate { if (logPath != null) Open(WindowsInstallationBackend.SystemTool("notepad.exe"), WindowsInstallationBackend.Quote(logPath)); };
        Window.Closing += delegate(object sender, CancelEventArgs e) { if (installing) { e.Cancel = true; SetStatus("正在安装", "请等待当前驱动安装完成后再关闭窗口。"); } };
        UpdateControls();
    }

    private void AddBrand(string brand, Driver[] packages, Panel parent, bool wide)
    {
        var rows = new UniformGrid { Columns = wide ? 2 : 1, Margin = new Thickness(-2, 5, -2, -2) };
        foreach (var package in packages)
        {
            var check = new CheckBox { Style = (Style)Window.FindResource("DriverCard"), IsChecked = false, IsEnabled = Computer.Supports(package), Margin = new Thickness(2), ToolTip = package.Description + "\n" + string.Join(" / ", package.InstallFiles.Keys) };
            Checks.Add(package.Id, check);
            var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            labels.Children.Add(new TextBlock { Text = package.Name, Foreground = Color("#17263F"), FontWeight = FontWeights.SemiBold, FontSize = 11.5, TextWrapping = TextWrapping.Wrap });
            labels.Children.Add(new TextBlock { Text = "v" + package.Version + (Computer.Supports(package) ? "" : " · 不适用"), FontSize = 10.5, Foreground = Color("#63728B"), Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap });
            check.Content = labels;
            check.Checked += delegate { UpdateControls(); }; check.Unchecked += delegate { UpdateControls(); }; rows.Children.Add(check);
        }
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = brand + (wide ? "  ·  " + packages.Length + " 项驱动" : ""), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Color("#263A59"), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(rows);
        var box = new Border { Child = panel, Background = Brushes.White, CornerRadius = new CornerRadius(8), BorderBrush = Color("#E1E7F1"), BorderThickness = new Thickness(1), Padding = new Thickness(8), Margin = wide ? new Thickness(0, 0, 0, 7) : new Thickness(3, 0, 3, 6) };
        Groups.Add(brand, box); parent.Children.Add(box);
    }

    private void Open(string path, string arguments)
    {
        try { Process.Start(new ProcessStartInfo(path, arguments) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(Window, ex.Message, "无法打开", MessageBoxButton.OK, MessageBoxImage.Information); }
    }
    internal void SelectManualIds(string text)
    {
        var ids = new HashSet<string>(text.Split(','), StringComparer.Ordinal);
        if (ids.Count == 0 || ids.Any(id => !Drivers.Any(d => d.Id == id && Computer.Supports(d)))) throw new ArgumentException("所选驱动无效或不支持此电脑。");
        Find<TabControl>("MainTabs").SelectedIndex = 1;
        foreach (var driver in Drivers) Checks[driver.Id].IsChecked = ids.Contains(driver.Id);
    }
    internal void UpdateControls()
    {
        if (Checks.Count != Drivers.Length) return;
        int manual = Checks.Values.Count(c => c.IsChecked == true);
        int needed = Scan == null ? 0 : Scan.MissingPackages.Length;
        Find<TextBlock>("SelectionCount").Text = Automatic ? (scanning ? "正在检测设备…" : Scan == null ? "请先检测已连接设备" : needed > 0 ? needed + " 类驱动可自动安装" : Scan.MissingCount > 0 ? "部分设备需要厂商驱动" : "未发现缺少驱动的设备") : "已选择 " + manual + " / " + Drivers.Length + " 项驱动";
        Find<Button>("InstallButton").Content = installing ? "正在安装，请稍候…" : Automatic ? "自动安装缺失驱动 →" : "安装所选驱动 →";
        Find<Button>("InstallButton").IsEnabled = !installing && !scanning && !downloadingUpdate && Computer.Supported && (Automatic ? Scan != null && needed > 0 : manual > 0);
        Find<Button>("ScanButton").IsEnabled = !scanning && !installing && !downloadingUpdate;
        Find<Button>("SelectAllButton").IsEnabled = !installing && !downloadingUpdate;
        Find<TabControl>("MainTabs").IsEnabled = !installing && !downloadingUpdate;
        foreach (var driver in Drivers) Checks[driver.Id].IsEnabled = !installing && !downloadingUpdate && Computer.Supports(driver);
        UpdateUpdateControls();
    }

    internal async Task RefreshScan()
    {
        if (scanning || installing || downloadingUpdate) return;
        scanning = true; Scan = null; Find<TextBlock>("ScanSummary").Text = "正在检测已连接设备…"; Find<TextBlock>("ScanDetail").Text = "读取设备状态、硬件 ID 和已安装驱动。"; UpdateControls();
        try { ApplyScan(await Task.Run(() => DeviceScanner.Scan(Computer, Drivers))); }
        catch (Exception ex) { Find<TextBlock>("ScanSummary").Text = "检测未完成"; Find<TextBlock>("ScanDetail").Text = ex.Message + " 请点击重新检测。"; }
        finally { scanning = false; UpdateControls(); }
    }
    internal void ApplyScan(ScanResult result)
    {
        Scan = result;
        Find<TextBlock>("ScanSummary").Text = result.MissingCount > 0 ? "发现 " + result.MissingCount + " 个设备缺少驱动" : result.AbnormalCount > 0 ? "发现 " + result.AbnormalCount + " 个设备需要检查" : result.Devices.Length == 0 ? "等待接入串口设备" : "已连接设备的驱动正常";
        Find<TextBlock>("ScanDetail").Text = "已检测 " + result.Devices.Length + " 个相关设备 · " + result.MissingPackages.Length + " 类可自动安装 · " + result.ScannedAt.ToString("HH:mm:ss");
        var list = Find<StackPanel>("DeviceList"); list.Children.Clear();
        if (result.Devices.Length == 0) list.Children.Add(new TextBlock { Text = "插入 USB 转串口设备后，点击“重新检测”。\n也可以在手动安装页按品牌选择驱动。", Foreground = Color("#8D9BB0"), TextAlignment = TextAlignment.Center, FontSize = 12, Margin = new Thickness(10, 52, 10, 10), LineHeight = 24 });
        foreach (var device in result.Devices)
        {
            var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            left.Children.Add(new TextBlock { Text = device.Name, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Color("#233951"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = device.Name });
            left.Children.Add(new TextBlock { Text = device.HardwareIds.FirstOrDefault() ?? device.InstanceId, FontSize = 10, Foreground = Color("#8794A8"), Margin = new Thickness(0, 5, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = string.Join("\n", device.HardwareIds) });
            string detail = device.Package != null ? device.Package.Brand + " · " + device.Package.Name : "系统 / 其他设备";
            left.Children.Add(new TextBlock { Text = detail + (device.DriverVersion.Length > 0 ? " · 已装 " + device.DriverVersion : ""), FontSize = 10, Foreground = Color("#8794A8"), Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis }); grid.Children.Add(left);
            var state = new TextBlock { Text = device.Status, FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center, Foreground = Color(device.ProblemCode == 0 ? "#25836E" : device.NeedsInstall ? "#315FD7" : "#C57D35"), MaxWidth = 155, TextWrapping = TextWrapping.Wrap }; Grid.SetColumn(state, 1); grid.Children.Add(state);
            list.Children.Add(new Border { Child = grid, Background = Brushes.White, BorderBrush = Color("#E1E7F1"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 7) });
        }
        UpdateControls();
    }

    private void SetStatus(string title, string detail)
    { Find<Border>("StatusPanel").Visibility = Visibility.Visible; Find<TextBlock>("StatusTitle").Text = title; Find<TextBlock>("StatusDetail").Text = detail; }
    private void Log(string text) { if (logPath != null) File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + Environment.NewLine, Encoding.UTF8); }
    internal async Task StartInstall()
    {
        if (installing || scanning || downloadingUpdate) return;
        bool automatic = Automatic; var selected = Drivers.Where(d => Checks[d.Id].IsChecked == true && Computer.Supports(d)).ToArray();
        if (!automatic && selected.Length == 0) return;
        if (!WindowsInstallationBackend.IsAdministrator())
        {
            try
            {
                string args = automatic ? "--auto-install" : "--install " + string.Join(",", selected.Select(d => d.Id));
                Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, args) { UseShellExecute = true, Verb = "runas" }); Window.Close();
            }
            catch (Win32Exception ex) { SetStatus("等待授权", ex.NativeErrorCode == 1223 ? "已取消管理员授权，可以稍后重试。" : ex.Message); }
            return;
        }
        installing = true; UpdateControls(); Find<ProgressBar>("Progress").IsIndeterminate = true;
        try
        {
            SetStatus("正在准备安装", automatic ? "重新检测设备，只处理当前缺少且可匹配的驱动。" : "正在校验所选驱动包。");
            string run = WindowsInstallationBackend.CreateRunDirectory(); logPath = Path.Combine(run, "install.log"); Find<Button>("LogButton").Visibility = Visibility.Visible;
            Log("Mode: " + (automatic ? "automatic (fresh scan)" : "manual: " + string.Join(",", selected.Select(d => d.Id))));
            string payload = Path.Combine(run, "Drivers"); await Task.Run(() => Bundle.Extract(payload));
            var backend = new WindowsInstallationBackend(Computer, Drivers, payload, run, Log);
            var result = await Task.Run(() => InstallationEngine.Run(backend, automatic, selected, message => {
                Log(message);
                Window.Dispatcher.Invoke(new Action(() => SetStatus(message.StartsWith("等待设备就绪") ? "正在确认设备状态" : "正在安装驱动", message)));
            }));
            ApplyScan(result.After);
            if (result.VerificationPending)
            {
                Find<TextBlock>("ScanSummary").Text = "安装已执行，设备状态待确认";
                Find<TextBlock>("ScanDetail").Text = "设备仍在初始化或连接发生变化，请稍后重新检测。";
            }
            string detail = "已处理 " + result.Packages + " 类驱动；当前缺失 " + result.After.MissingCount + " 个，其他异常 " + result.After.AbnormalCount + " 个。";
            if (result.VerificationPending) detail += " 设备状态尚未稳定，请稍后重新检测。";
            if (result.UnconfirmedDevices.Length > 0) detail += " " + result.UnconfirmedDevices.Length + " 个设备尚未重新出现，请检查连接。";
            if (result.Errors.Count > 0) { detail += " " + result.Errors.Count + " 项未完成，请查看日志。"; foreach (var error in result.Errors) Log(error); }
            if (result.NeedsReboot) detail += " 请保存工作后手动重启。";
            SetStatus(result.Errors.Count > 0 ? "部分项目需要处理" : result.VerificationPending ? "安装已执行，设备状态待确认" : result.After.MissingCount > 0 || result.After.AbnormalCount > 0 ? "安装已处理，设备仍需检查" : "安装处理完成", detail);
            Log("Automatic verification scans: " + result.VerificationScans + "; pending=" + result.VerificationPending + "; " + detail);
        }
        catch (Exception ex) { SetStatus("安装未完成", ex.Message); try { Log(ex.ToString()); } catch { } }
        finally { installing = false; Find<ProgressBar>("Progress").IsIndeterminate = false; UpdateControls(); }
    }
}
