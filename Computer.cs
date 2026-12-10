using System;
using System.Runtime.InteropServices;
using System.Linq;
using Microsoft.Win32;
internal sealed class Computer
{
    public string Architecture, Name, Detail;
    public uint Build;
    public bool Supported { get { return Build >= 17134 && new[] { "x86", "x64", "ARM64" }.Contains(Architecture); } }
    public bool Supports(Driver driver) { return Supported && driver.InstallFiles.ContainsKey(Architecture); }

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

