using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;

[assembly: AssemblyTitle("USB 串口驱动安装器")]
[assembly: AssemblyDescription("自动检测缺失驱动，按品牌选择安装 USB 和 PCIe 串口驱动")]
[assembly: AssemblyProduct("USB 串口驱动安装器")]

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        bool diagnostic = args.Length == 2 && (args[0] == "--verify" || args[0] == "--self-test" || args[0] == "--check-update");
        try
        {
            if (diagnostic && args[0] == "--check-update")
            {
                var latest = Updates.Check("0.0.0", System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                if (latest == null) throw new InvalidDataException("没有可检查的正式版本。");
                File.WriteAllText(args[1], "PASS\r\nGitHub metadata-only check\r\nCurrent: " + Catalog.VersionInfo()["version"] + "\r\nLatest stable: " + latest.Version + "\r\nAsset: " + latest.Installer.name + "\r\nSize: " + latest.Installer.size + "\r\nSHA-256: " + Updates.Digest(latest.Installer.digest) + "\r\nNo installer was downloaded.\r\n", Encoding.UTF8);
                return 0;
            }
            if (diagnostic) return SelfTest.Verify(args[1], args[0] == "--self-test");
            bool automatic = args.Length == 1 && args[0] == "--auto-install";
            bool manual = args.Length == 2 && args[0] == "--install";
            if (args.Length != 0 && !automatic && !manual) throw new ArgumentException("无效的启动参数。");
            if ((automatic || manual) && !WindowsInstallationBackend.IsAdministrator()) throw new InvalidOperationException("请打开安装器并点击安装按钮，完成管理员授权。");
            var app = new Application(); var installer = new Installer(Computer.Detect());
            if (manual) installer.SelectManualIds(args[1]);
            bool started = false;
            installer.Window.ContentRendered += async delegate
            {
                if (started) return; started = true;
                if (manual) await installer.StartInstall();
                else
                {
                    var updateCheck = automatic ? System.Threading.Tasks.Task.FromResult(0) : installer.CheckForUpdates();
                    await installer.RefreshScan(); if (automatic) await installer.StartInstall();
                    await updateCheck;
                }
            };
            app.Run(installer.Window); return 0;
        }
        catch (Exception ex)
        {
            if (diagnostic) File.WriteAllText(args[1], "FAIL\r\n" + ex, Encoding.UTF8);
            else MessageBox.Show(ex.Message, "USB 串口驱动安装器", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }
}
