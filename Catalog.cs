using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

internal sealed class Driver
{
    public string Id { get; set; }
    public string Brand { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public string Version { get; set; }
    public string Badge { get; set; }
    public string Color { get; set; }
    public string Folder { get; set; }
    public Dictionary<string, string[]> InstallFiles { get; set; }
    public string[] HardwareIds { get; set; }
    public string[] FilesFor(Computer computer) { return InstallFiles.ContainsKey(computer.Architecture) ? InstallFiles[computer.Architecture] : new string[0]; }
}

internal static class Catalog
{
    internal const string RepositoryUrl = "https://github.com/youshidada/usb-serial-driver-installer";
    internal static Driver[] Load()
    {
        using (var reader = new StreamReader(Bundle.Resource("catalog.json")))
            return new JavaScriptSerializer().Deserialize<Driver[]>(reader.ReadToEnd());
    }
    internal static Dictionary<string, string> VersionInfo()
    {
        using (var reader = new StreamReader(Bundle.Resource("version.json")))
            return new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(reader.ReadToEnd());
    }
    internal static Driver Match(IEnumerable<string> hardwareIds, Driver[] drivers)
    {
        // Compare complete hardware IDs; never infer a package from VID alone.
        var ids = new HashSet<string>(hardwareIds ?? new string[0], StringComparer.OrdinalIgnoreCase);
        return drivers.Select(d => new { Driver = d, Score = (d.HardwareIds ?? new string[0]).Where(ids.Contains).Select(id => id.Length).DefaultIfEmpty(0).Max() })
            .Where(m => m.Score > 0).OrderByDescending(m => m.Score).Select(m => m.Driver).FirstOrDefault();
    }
}
