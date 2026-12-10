using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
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
        foreach (var driver in Catalog.Load())
            foreach (string file in driver.InstallFiles.Values.SelectMany(files => files).Distinct())
                if (!File.Exists(Path.Combine(root, file))) throw new InvalidDataException("缺少驱动安装入口：" + file);
        return seen.Count;
    }
}

