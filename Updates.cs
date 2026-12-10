using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class ReleaseAsset
{
    public string name { get; set; }
    public string browser_download_url { get; set; }
    public string digest { get; set; }
    public long size { get; set; }
}
internal sealed class GithubRelease
{
    public string tag_name { get; set; }
    public string name { get; set; }
    public string body { get; set; }
    public string html_url { get; set; }
    public bool draft { get; set; }
    public bool prerelease { get; set; }
    public ReleaseAsset[] assets { get; set; }
}
internal sealed class AvailableUpdate
{
    public string Version, Notes, PageUrl, Tag, VerifiedHash;
    public ReleaseAsset Installer, Checksums;
}

internal static class Updates
{
    [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileEx(string source, string destination, uint flags);
    internal const string LatestApi = "https://api.github.com/repos/youshidada/usb-serial-driver-installer/releases/latest";
    internal const long MaximumInstallerSize = 256L * 1024 * 1024;
    internal static string CacheRoot { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "USBSerialDriverSetup", "Updates"); } }
    internal static Version ParseVersion(string tag)
    {
        if (tag == null || !Regex.IsMatch(tag, @"^[vV]?[0-9]+\.[0-9]+\.[0-9]+$")) throw new InvalidDataException("更新版本号无效。");
        Version value;
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out value)) throw new InvalidDataException("更新版本号无效。");
        return value;
    }
    internal static AvailableUpdate ParseRelease(string json, string currentVersion)
    {
        var release = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }.Deserialize<GithubRelease>(json);
        if (release == null) throw new InvalidDataException("更新信息为空。");
        if (release.draft || release.prerelease) return null;
        var version = ParseVersion(release.tag_name);
        if (version <= ParseVersion(currentVersion)) return null;
        string page = Catalog.RepositoryUrl + "/releases/tag/" + release.tag_name;
        if (!string.Equals(page, release.html_url, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("更新来源不是本项目。");
        string expected = "USBSerialDriverSetup-v" + version.ToString(3) + ".exe";
        var assets = release.assets ?? new ReleaseAsset[0];
        var installer = assets.SingleOrDefault(a => a.name == expected);
        if (installer == null || installer.size <= 0 || installer.size > MaximumInstallerSize) throw new InvalidDataException("该版本没有可用的安装包，请前往项目页面查看。");
        ValidateAssetUrl(installer.browser_download_url, release.tag_name, expected);
        var checksums = assets.SingleOrDefault(a => a.name == "SHA256SUMS.txt");
        if (checksums != null) ValidateAssetUrl(checksums.browser_download_url, release.tag_name, checksums.name);
        if (Digest(installer.digest) == null && checksums == null) throw new InvalidDataException("该版本缺少文件校验信息。");
        return new AvailableUpdate { Version = version.ToString(3), Tag = release.tag_name, Notes = string.IsNullOrWhiteSpace(release.body) ? "此版本未填写更新说明。" : release.body, PageUrl = page, Installer = installer, Checksums = checksums };
    }
    private static void ValidateAssetUrl(string value, string tag, string name)
    {
        Uri uri;
        string expected = "/youshidada/usb-serial-driver-installer/releases/download/" + tag + "/" + name;
        if (!Uri.TryCreate(value, UriKind.Absolute, out uri) || uri.Scheme != "https" || uri.Host != "github.com" || uri.UserInfo.Length != 0 || uri.AbsolutePath != expected || !uri.IsDefaultPort)
            throw new InvalidDataException("更新文件地址无效。");
    }
    internal static string Digest(string value) { return value != null && Regex.IsMatch(value, @"^sha256:[0-9a-fA-F]{64}$") ? value.Substring(7).ToLowerInvariant() : null; }
    internal static string Checksum(string manifest, string name)
    {
        foreach (string line in manifest.Split('\n'))
        {
            var match = Regex.Match(line.Trim(), @"^([0-9a-fA-F]{64})[ \t]+\*?(.+)$");
            if (match.Success && match.Groups[2].Value == name) return match.Groups[1].Value.ToLowerInvariant();
        }
        throw new InvalidDataException("校验清单中没有本次更新文件。");
    }
    internal static string Hash(string path)
    {
        using (var stream = File.OpenRead(path)) using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
    internal static void ValidateFile(string path, long size, string hash)
    {
        if (new FileInfo(path).Length != size || !string.Equals(Hash(path), hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("更新文件校验失败，请重试下载。");
        using (var stream = File.OpenRead(path)) if (stream.ReadByte() != 'M' || stream.ReadByte() != 'Z') throw new InvalidDataException("下载内容不是 Windows 程序。");
    }
    internal static void SaveDownload(string source, string destination, long size, string hash, CancellationToken cancellation)
    {
        destination = Path.GetFullPath(destination);
        if (string.Equals(destination, Path.GetFullPath(System.Reflection.Assembly.GetExecutingAssembly().Location), StringComparison.OrdinalIgnoreCase)) throw new IOException("不能覆盖正在运行的安装器。");
        ValidateFile(source, size, hash);
        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            File.Copy(source, temporary, false); ValidateFile(temporary, size, hash); cancellation.ThrowIfCancellationRequested();
            // Same-directory replacement avoids an interval with a missing destination.
            // REPLACE_EXISTING is authorized by SaveFileDialog's overwrite confirmation.
            if (!MoveFileEx(temporary, destination, 0x1 | 0x8)) throw new Win32Exception(Marshal.GetLastWin32Error(), "无法保存更新文件。");
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private static HttpClient Client()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false, AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate });
        client.Timeout = Timeout.InfiniteTimeSpan;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("USBSerialDriverSetup/" + Catalog.VersionInfo()["version"]);
        return client;
    }
    private static bool Allowed(Uri uri)
    {
        return uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 && new[] { "api.github.com", "github.com", "release-assets.githubusercontent.com", "objects.githubusercontent.com" }.Contains(uri.Host);
    }
    private static async Task<HttpResponseMessage> Get(HttpClient client, string url, CancellationToken cancellation)
    {
        var uri = new Uri(url);
        for (int redirect = 0; redirect < 6; redirect++)
        {
            if (!Allowed(uri)) throw new InvalidDataException("更新下载被重定向到未知地址。");
            using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
            {
                request.Headers.Accept.ParseAdd(uri.Host == "api.github.com" ? "application/vnd.github+json" : "application/octet-stream");
                var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
                int status = (int)response.StatusCode;
                if (status >= 300 && status < 400 && response.Headers.Location != null)
                {
                    uri = response.Headers.Location.IsAbsoluteUri ? response.Headers.Location : new Uri(uri, response.Headers.Location);
                    response.Dispose(); continue;
                }
                if (status != 200) { response.Dispose(); throw new IOException("GitHub 暂时无法访问（HTTP " + status + "），可稍后重试。"); }
                return response;
            }
        }
        throw new IOException("更新下载重定向次数过多。");
    }
    private static async Task<string> Text(HttpClient client, string url, int maximum, CancellationToken cancellation)
    {
        using (var response = await Get(client, url, cancellation).ConfigureAwait(false))
        using (cancellation.Register(response.Dispose))
        using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
        using (var output = new MemoryStream())
        {
            var bytes = new byte[8192]; int count;
            while ((count = await stream.ReadAsync(bytes, 0, bytes.Length, cancellation).ConfigureAwait(false)) > 0)
            { if (output.Length + count > maximum) throw new InvalidDataException("更新信息过大。"); output.Write(bytes, 0, count); }
            return Encoding.UTF8.GetString(output.ToArray());
        }
    }
    internal static async Task<AvailableUpdate> Check(string currentVersion, CancellationToken cancellation, Func<string, CancellationToken, Task<string>> metadata = null)
    {
        cancellation.ThrowIfCancellationRequested();
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
        using (var client = Client())
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            string json = metadata == null ? await Text(client, LatestApi, 2 * 1024 * 1024, timeout.Token).ConfigureAwait(false) : await metadata(LatestApi, timeout.Token).ConfigureAwait(false);
            return ParseRelease(json, currentVersion);
        }
    }
    internal static async Task<string> Download(AvailableUpdate update, IProgress<int> progress, CancellationToken cancellation)
    {
        string name = "USBSerialDriverSetup-v" + ParseVersion(update.Version).ToString(3) + ".exe";
        if (update.Installer.name != name || ParseVersion(update.Tag) != ParseVersion(update.Version)) throw new InvalidDataException("更新安装包信息无效。");
        ValidateAssetUrl(update.Installer.browser_download_url, update.Tag, name);
        if (update.Checksums != null) ValidateAssetUrl(update.Checksums.browser_download_url, update.Tag, "SHA256SUMS.txt");
        string directory = Path.Combine(CacheRoot, "v" + ParseVersion(update.Version).ToString(3) + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, update.Installer.name), partial = path + ".part";
        try
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            using (var client = Client())
            {
                timeout.CancelAfter(TimeSpan.FromMinutes(10));
                string expected = Digest(update.Installer.digest);
                if (expected == null) expected = Checksum(await Text(client, update.Checksums.browser_download_url, 65536, timeout.Token).ConfigureAwait(false), update.Installer.name);
                using (var response = await Get(client, update.Installer.browser_download_url, timeout.Token).ConfigureAwait(false))
                using (timeout.Token.Register(response.Dispose))
                using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                {
                    if (response.Content.Headers.ContentLength.HasValue && response.Content.Headers.ContentLength.Value != update.Installer.size) throw new InvalidDataException("更新文件长度不符。");
                    var buffer = new byte[65536]; long total = 0; int read, last = -1;
                    while ((read = await input.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) > 0)
                    {
                        total += read; if (total > update.Installer.size || total > MaximumInstallerSize) throw new InvalidDataException("下载内容超出安装包长度。");
                        await output.WriteAsync(buffer, 0, read, timeout.Token).ConfigureAwait(false);
                        int percentage = (int)(total * 100 / update.Installer.size);
                        if (percentage != last) { progress.Report(percentage); last = percentage; }
                    }
                }
                ValidateFile(partial, update.Installer.size, expected); timeout.Token.ThrowIfCancellationRequested();
                File.Move(partial, path); update.VerifiedHash = expected; return path;
            }
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }
}
