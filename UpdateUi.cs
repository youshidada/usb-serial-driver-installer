using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

internal interface IUpdateService
{
    Task<AvailableUpdate> Check(string currentVersion, CancellationToken cancellation);
    Task<string> Download(AvailableUpdate update, IProgress<int> progress, CancellationToken cancellation);
}
internal sealed class GithubUpdateService : IUpdateService
{
    public Task<AvailableUpdate> Check(string version, CancellationToken cancellation) { return Updates.Check(version, cancellation); }
    public Task<string> Download(AvailableUpdate update, IProgress<int> progress, CancellationToken cancellation) { return Updates.Download(update, progress, cancellation); }
}

internal sealed partial class Installer
{
    private IUpdateService updateService;
    private readonly CancellationTokenSource updateLifetime = new CancellationTokenSource();
    private CancellationTokenSource downloadCancellation;
    private bool checkingUpdates, downloadingUpdate, closed;
    private AvailableUpdate availableUpdate;
    private Window updateWindow;
    private string savedUpdate;

    private void InitializeUpdates(IUpdateService service)
    {
        updateService = service ?? new GithubUpdateService();
        Find<Button>("CheckUpdateButton").Click += async delegate
        {
            if (availableUpdate != null) ShowUpdate(); else await CheckForUpdates();
        };
        Window.Closed += delegate { closed = true; updateLifetime.Cancel(); };
    }
    internal async Task CheckForUpdates(bool showDialog = true)
    {
        if (checkingUpdates || downloadingUpdate || closed) return;
        checkingUpdates = true;
        var button = Find<Button>("CheckUpdateButton"); button.Content = "正在检查更新…"; button.IsEnabled = false;
        try
        {
            var found = await updateService.Check(Catalog.VersionInfo()["version"], updateLifetime.Token);
            if (closed) return;
            availableUpdate = found;
            button.Content = found == null ? "已是最新版本" : "新版 v" + found.Version + " ↗";
            button.ToolTip = found == null ? "点击重新检查 GitHub 正式发布版" : "查看版本号和更新说明";
            if (found != null && showDialog && !installing && Window.IsVisible) ShowUpdate();
        }
        catch (Exception)
        {
            if (!closed) { availableUpdate = null; button.Content = "检查更新 · 重试"; button.ToolTip = "暂时无法获取 GitHub 更新，不影响离线驱动安装。点击重试。"; }
        }
        finally { checkingUpdates = false; if (!closed) UpdateControls(); }
    }
    internal Window CreateUpdateWindow(AvailableUpdate update)
    {
        Window dialog;
        using (var xaml = Bundle.Resource("UpdateWindow.xaml")) dialog = (Window)XamlReader.Load(xaml);
        dialog.Icon = Window.Icon; dialog.Resources.MergedDictionaries.Add(Window.Resources);
        dialog.Width = Math.Min(dialog.Width, SystemParameters.WorkArea.Width); dialog.Height = Math.Min(dialog.Height, SystemParameters.WorkArea.Height);
        dialog.MinWidth = Math.Min(dialog.MinWidth, dialog.Width); dialog.MinHeight = Math.Min(dialog.MinHeight, dialog.Height);
        ((TextBlock)dialog.FindName("UpdateTitle")).Text = "发现新版本 v" + update.Version;
        ((TextBlock)dialog.FindName("UpdateVersions")).Text = "当前版本 v" + Catalog.VersionInfo()["version"] + "  →  最新正式版 v" + update.Version;
        // Release text is untrusted plain text: it cannot execute HTML or launch links.
        ((TextBox)dialog.FindName("ReleaseNotes")).Text = update.Notes;
        ((Button)dialog.FindName("ReleasePageButton")).Click += delegate { Open(update.PageUrl, ""); };
        ((Button)dialog.FindName("LaterButton")).Click += delegate { dialog.Close(); };
        ((Button)dialog.FindName("DownloadUpdateButton")).Click += async delegate
        {
            if (savedUpdate != null && File.Exists(savedUpdate))
                Open(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "/select," + WindowsInstallationBackend.Quote(savedUpdate));
            else await DownloadUpdate(dialog, update);
        };
        dialog.Closing += delegate { if (downloadCancellation != null) downloadCancellation.Cancel(); };
        return dialog;
    }
    private void ShowUpdate()
    {
        if (updateWindow != null) { updateWindow.Activate(); return; }
        if (availableUpdate == null || closed) return;
        savedUpdate = null;
        updateWindow = CreateUpdateWindow(availableUpdate);
        updateWindow.Owner = Window;
        updateWindow.Closed += delegate { updateWindow = null; };
        UpdateControls(); updateWindow.Show();
    }
    private void UpdateUpdateControls()
    {
        Find<Button>("CheckUpdateButton").IsEnabled = !checkingUpdates && !downloadingUpdate;
        if (updateWindow != null) ((Button)updateWindow.FindName("DownloadUpdateButton")).IsEnabled = !installing && !scanning && !downloadingUpdate;
    }
    private async Task DownloadUpdate(Window dialog, AvailableUpdate update)
    {
        if (downloadingUpdate || installing || scanning || closed) return;
        var save = new Microsoft.Win32.SaveFileDialog { Title = "保存新版安装器", FileName = update.Installer.name, Filter = "安装程序 (*.exe)|*.exe", DefaultExt = ".exe", AddExtension = true, OverwritePrompt = true, CheckPathExists = true };
        if (save.ShowDialog(dialog) != true) return;
        var status = (TextBlock)dialog.FindName("UpdateStatus");
        if (string.Equals(Path.GetFullPath(save.FileName), Path.GetFullPath(Assembly.GetExecutingAssembly().Location), StringComparison.OrdinalIgnoreCase))
        { status.Text = "请将新版另存为一个文件，关闭旧版后再手动替换。"; return; }
        if (!string.Equals(Path.GetExtension(save.FileName), ".exe", StringComparison.OrdinalIgnoreCase)) { status.Text = "请使用 .exe 文件名保存更新。"; return; }
        downloadingUpdate = true;
        var cancel = CancellationTokenSource.CreateLinkedTokenSource(updateLifetime.Token); downloadCancellation = cancel;
        ((Button)dialog.FindName("LaterButton")).Content = "取消下载";
        UpdateControls(); status.Text = "正在下载更新… 0%";
        try
        {
            string staged = await updateService.Download(update, new Progress<int>(p => { if (!closed && downloadingUpdate) status.Text = "正在下载更新… " + p + "%"; }), cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            await Task.Run(() => Updates.SaveDownload(staged, save.FileName, update.Installer.size, update.VerifiedHash, cancel.Token));
            savedUpdate = save.FileName;
            status.Text = "下载完成，SHA-256 校验通过。请关闭旧版后运行新版本。\n" + savedUpdate;
            ((Button)dialog.FindName("DownloadUpdateButton")).Content = "打开文件夹";
        }
        catch (OperationCanceledException) { if (!closed) status.Text = "下载已取消或超时，可以稍后重试。"; }
        catch (Exception ex) { if (!closed) status.Text = "下载未完成：" + ex.Message + " 驱动安装仍可照常使用。"; }
        finally
        {
            downloadingUpdate = false; downloadCancellation = null; cancel.Dispose();
            if (!closed) { ((Button)dialog.FindName("LaterButton")).Content = "关闭"; UpdateControls(); }
        }
    }
}
