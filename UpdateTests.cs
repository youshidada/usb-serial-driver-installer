using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Controls;

internal static class UpdateTests
{
    private static void Check(bool condition, string description) { if (!condition) throw new InvalidOperationException(description); }
    private static void Reject(Action operation, string description)
    {
        bool rejected = false;
        try { operation(); } catch (InvalidDataException) { rejected = true; }
        Check(rejected, description);
    }
    internal static string Fixture(string tag = "v99.10.0", bool prerelease = false, bool draft = false)
    {
        string name = "USBSerialDriverSetup-v" + tag.TrimStart('v') + ".exe";
        return new JavaScriptSerializer().Serialize(new GithubRelease {
            tag_name = tag, draft = draft, prerelease = prerelease,
            html_url = Catalog.RepositoryUrl + "/releases/tag/" + tag,
            body = "## 更新说明\r\n修复检测结果，并保留离线安装。\r\n<script>不应执行</script> & 中文说明",
            assets = new[] { new ReleaseAsset { name = name, size = 1024, digest = "sha256:" + new string('a', 64), browser_download_url = Catalog.RepositoryUrl + "/releases/download/" + tag + "/" + name } }
        });
    }
    internal sealed class Service : IUpdateService
    {
        internal int Checks, Downloads;
        internal bool Offline;
        public Task<AvailableUpdate> Check(string version, CancellationToken cancellation)
        {
            Checks++;
            return Updates.Check(version, cancellation, (url, token) => { if (Offline) throw new IOException("Simulated offline/API error"); return Task.FromResult(Fixture()); });
        }
        public Task<string> Download(AvailableUpdate update, IProgress<int> progress, CancellationToken cancellation)
        { Downloads++; throw new InvalidOperationException("Download was not authorized by a button click"); }
    }
    internal static void Verify(StringBuilder report, string directory)
    {
        Check(Updates.ParseVersion("v1.10.0") > Updates.ParseVersion("1.9.99"), "Version comparison used strings");
        Check(Updates.ParseVersion("1.3.10") > Updates.ParseVersion("v1.3.9"), "Patch comparison is incorrect");
        Reject(() => Updates.ParseVersion("v1.4.0-rc.1"), "Prerelease tag accepted");
        Reject(() => Updates.ParseVersion("v1.4.0/../bad"), "Invalid version tag accepted");
        var update = Updates.ParseRelease(Fixture(), "1.3.0");
        Check(update.Version == "99.10.0" && update.Notes.Contains("中文说明"), "Latest stable version or release notes lost");
        Check(Updates.ParseRelease(Fixture("v1.3.0"), "1.3.0") == null, "Equal version offered");
        Check(Updates.ParseRelease(Fixture("v1.2.1"), "1.3.0") == null, "Downgrade offered");
        Check(Updates.ParseRelease(Fixture(prerelease: true), "1.3.0") == null, "GitHub prerelease offered");
        Check(Updates.ParseRelease(Fixture(draft: true), "1.3.0") == null, "GitHub draft offered");
        Reject(() => Updates.ParseRelease(Fixture().Replace("https://github.com/", "https://example.org/"), "1.3.0"), "External update URL accepted");
        Reject(() => Updates.ParseRelease(Fixture().Replace("/releases/download/", "/other-project/download/"), "1.3.0"), "Wrong project download accepted");
        Reject(() => Updates.ParseRelease("null", "1.3.0"), "Empty release metadata accepted");
        Reject(() => Updates.ParseRelease(Fixture().Replace("sha256:", "sha512:"), "1.3.0"), "Unverifiable update accepted");
        var requests = new List<string>();
        Updates.Check("1.3.0", CancellationToken.None, (url, token) => { requests.Add(url); return Task.FromResult(Fixture()); }).GetAwaiter().GetResult();
        Check(requests.SequenceEqual(new[] { Updates.LatestApi }), "Checking for updates requested a download asset");
        bool failed = false;
        try { Updates.Check("1.3.0", CancellationToken.None, (url, token) => { throw new IOException("Simulated API failure"); }).GetAwaiter().GetResult(); } catch (IOException) { failed = true; }
        Check(failed, "API failure was reported as up to date");
        string executable = Path.Combine(directory, "update-valid.exe"), output = Path.Combine(directory, "update-saved.exe");
        var bytes = new byte[1024]; bytes[0] = (byte)'M'; bytes[1] = (byte)'Z'; File.WriteAllBytes(executable, bytes);
        string hash = Updates.Hash(executable);
        Updates.ValidateFile(executable, bytes.Length, hash);
        Reject(() => Updates.ValidateFile(executable, 12, hash), "Truncated file accepted");
        Reject(() => Updates.ValidateFile(executable, bytes.Length, new string('0', 64)), "Wrong checksum accepted");
        File.WriteAllText(output, "existing file");
        Reject(() => Updates.SaveDownload(executable, output, bytes.Length, new string('0', 64), CancellationToken.None), "Invalid download overwrote a file");
        Check(File.ReadAllText(output) == "existing file", "Existing download destination was damaged");
        bool cancelled = false;
        using (var cancel = new CancellationTokenSource())
        {
            cancel.Cancel();
            try { Updates.SaveDownload(executable, output, bytes.Length, hash, cancel.Token); } catch (OperationCanceledException) { cancelled = true; }
        }
        Check(cancelled && File.ReadAllText(output) == "existing file", "Cancelled download changed its destination");
        Updates.SaveDownload(executable, output, bytes.Length, hash, CancellationToken.None);
        Check(Updates.Hash(output) == hash && !Directory.GetFiles(directory, "*.part").Any(), "Verified download was not saved intact");
        Check(Updates.Checksum(hash + "  USBSerialDriverSetup-v1.4.0.exe\n", "USBSerialDriverSetup-v1.4.0.exe") == hash, "Checksum manifest parsing failed");
        report.AppendLine("Updates: stable-release parsing, draft/prerelease exclusion, numeric comparisons, metadata-only checks, API failures, SHA-256/length checks, cancellation and safe saving passed (no live downloads)");
    }
    internal static void VerifyUi(Installer installer, Service service, StringBuilder report, string reportPath)
    {
        installer.CheckForUpdates(false).GetAwaiter().GetResult();
        Check(service.Checks == 1 && service.Downloads == 0, "Startup update check downloaded an installer");
        Check(Convert.ToString(installer.Find<Button>("CheckUpdateButton").Content).Contains("99.10.0"), "New release version was not displayed");
        var available = Updates.ParseRelease(Fixture(), "1.3.0");
        var dialog = installer.CreateUpdateWindow(available);
        Check(((TextBox)dialog.FindName("ReleaseNotes")).Text == available.Notes, "Full release notes were not displayed as plain text");
        Check(Convert.ToString(((Button)dialog.FindName("DownloadUpdateButton")).Content) == "下载更新", "Missing explicit download button");
        bool rendered = SelfTest.RenderWindow(dialog, Path.Combine(Path.GetDirectoryName(reportPath), "update-dialog-test.png"));
        if (rendered) report.AppendLine("Update dialog PNG: generated with simulated v99.10.0 metadata (not a published release)");
        dialog.Close();
        service.Offline = true;
        installer.CheckForUpdates(false).GetAwaiter().GetResult();
        Check(service.Checks == 2 && service.Downloads == 0 && installer.Find<Button>("CheckUpdateButton").IsEnabled, "Offline update check blocked retries or downloaded data");
        Check(Convert.ToString(installer.Find<Button>("CheckUpdateButton").Content).Contains("重试"), "Offline check claimed to be up to date");
        Check(installer.Find<TabControl>("MainTabs").IsEnabled, "Offline check blocked driver controls");
        report.AppendLine("Update UI: newer version/full plain-text notes, explicit download control, no download before click, offline retries and independent driver controls passed");
    }
}
