using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

internal sealed class DetectedDevice
{
    public string InstanceId, Name, DriverVersion, Service;
    public string[] HardwareIds = new string[0];
    public int ProblemCode;
    public Driver Package;
    public bool ArchitectureSupported;
    public bool IsPort;
    public bool NeedsInstall { get { return ProblemCode == 28 && Package != null && ArchitectureSupported; } }
    public string Status
    {
        get
        {
            if (ProblemCode < 0) return "状态读取失败";
            if (ProblemCode == 0) return "驱动正常";
            if (ProblemCode == 28 && Package == null) return "缺少驱动 · 暂无匹配包";
            if (ProblemCode == 28 && !ArchitectureSupported) return "缺少驱动 · 架构不适用";
            if (ProblemCode == 28) return "缺少驱动 · 可自动安装";
            if (ProblemCode == 22) return "设备已禁用";
            return "设备异常 · 代码 " + ProblemCode;
        }
    }
}

internal sealed class ScanResult
{
    public DateTime ScannedAt = DateTime.Now;
    public DetectedDevice[] Devices = new DetectedDevice[0];
    public Driver[] MissingPackages { get { return Devices.Where(d => d.NeedsInstall).Select(d => d.Package).GroupBy(d => d.Id).Select(g => g.First()).ToArray(); } }
    public int MissingCount { get { return Devices.Count(d => d.ProblemCode == 28); } }
    public int AbnormalCount { get { return Devices.Count(d => d.ProblemCode != 0 && d.ProblemCode != 28); } }
}

internal static class DeviceScanner
{
    private static readonly Guid PortsClass = new Guid("4d36e978-e325-11ce-bfc1-08002be10318");
    [StructLayout(LayoutKind.Sequential)]
    internal struct DeviceInfo { public uint Size; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(IntPtr classGuid, string enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref DeviceInfo info);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceRegistryProperty(IntPtr set, ref DeviceInfo info, uint property, out uint type, byte[] buffer, uint size, out uint required);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInstanceId(IntPtr set, ref DeviceInfo info, StringBuilder id, uint size, out uint required);
    [DllImport("setupapi.dll", SetLastError = true)] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("cfgmgr32.dll")] private static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint devInst, uint flags);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiOpenDeviceInfo(IntPtr set, string instanceId, IntPtr parent, uint flags, ref DeviceInfo info);
    [DllImport("newdev.dll", SetLastError = true)]
    private static extern bool DiInstallDevice(IntPtr parent, IntPtr set, ref DeviceInfo info, IntPtr driverInfo, uint flags, [MarshalAs(UnmanagedType.Bool)] out bool reboot);

    private static IntPtr OpenSet()
    {
        IntPtr set = SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, 2 | 4);
        if (set == new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error(), "无法枚举已连接设备。");
        return set;
    }
    private static string[] Property(IntPtr set, ref DeviceInfo info, uint property)
    {
        uint required, type;
        SetupDiGetDeviceRegistryProperty(set, ref info, property, out type, null, 0, out required);
        if (required == 0) return new string[0];
        var bytes = new byte[required];
        if (!SetupDiGetDeviceRegistryProperty(set, ref info, property, out type, bytes, required, out required)) return new string[0];
        return Encoding.Unicode.GetString(bytes).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
    }
    private static string First(IntPtr set, ref DeviceInfo info, uint property) { return Property(set, ref info, property).FirstOrDefault() ?? ""; }

    internal static ScanResult Scan(Computer computer, Driver[] packages)
    {
        var rows = new List<DetectedDevice>(); IntPtr set = OpenSet();
        try
        {
            for (uint i = 0; ; i++)
            {
                var info = new DeviceInfo { Size = (uint)Marshal.SizeOf(typeof(DeviceInfo)) };
                if (!SetupDiEnumDeviceInfo(set, i, ref info))
                {
                    int error = Marshal.GetLastWin32Error(); if (error == 259) break;
                    throw new Win32Exception(error, "设备枚举中断，请重新检测。");
                }
                var hardwareIds = Property(set, ref info, 1);
                var package = Catalog.Match(hardwareIds, packages);
                uint flags, problem; uint result = CM_Get_DevNode_Status(out flags, out problem, info.DevInst, 0);
                int code = result == 0 ? ((flags & 0x400) != 0 ? (int)problem : 0) : -1;
                bool unknownBus = code == 28 && hardwareIds.Any(id => id.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase) || id.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase));
                if (package == null && info.ClassGuid != PortsClass && !unknownBus) continue;
                var instance = new StringBuilder(1024); uint needed;
                if (!SetupDiGetDeviceInstanceId(set, ref info, instance, (uint)instance.Capacity, out needed)) throw new Win32Exception(Marshal.GetLastWin32Error(), "设备标识读取失败。");
                string version = "", driverKey = First(set, ref info, 9);
                if (driverKey.Length > 0)
                    using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + driverKey))
                        if (key != null) version = Convert.ToString(key.GetValue("DriverVersion", ""));
                string name = First(set, ref info, 12);
                if (name.Length == 0) name = First(set, ref info, 0);
                rows.Add(new DetectedDevice { InstanceId = instance.ToString(), Name = name.Length == 0 ? "未命名 USB 设备" : name, HardwareIds = hardwareIds, DriverVersion = version,
                    Service = First(set, ref info, 4), ProblemCode = code, Package = package, IsPort = info.ClassGuid == PortsClass, ArchitectureSupported = package != null && computer.Supports(package) });
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return new ScanResult { Devices = rows.OrderByDescending(d => d.NeedsInstall).ThenByDescending(d => d.ProblemCode != 0).ThenByDescending(d => d.IsPort).ThenBy(d => d.Name).ToArray() };
    }

    internal static bool InstallMissingDevice(string instanceId, Driver package, Computer computer)
    {
        IntPtr set = OpenSet();
        try
        {
            var info = new DeviceInfo { Size = (uint)Marshal.SizeOf(typeof(DeviceInfo)) };
            if (!SetupDiOpenDeviceInfo(set, instanceId, IntPtr.Zero, 0, ref info)) throw new Win32Exception(Marshal.GetLastWin32Error(), "设备已断开，请重新检测。");
            uint flags, problem;
            if (CM_Get_DevNode_Status(out flags, out problem, info.DevInst, 0) != 0) throw new InvalidOperationException("无法确认设备状态，已跳过安装。");
            if ((flags & 0x400) == 0 || problem != 28) return false; // Device became healthy since the scan.
            var current = Catalog.Match(Property(set, ref info, 1), Catalog.Load());
            if (current == null || current.Id != package.Id || !computer.Supports(current)) throw new InvalidOperationException("设备与驱动不再匹配，请重新检测。");
            bool reboot;
            if (!DiInstallDevice(IntPtr.Zero, set, ref info, IntPtr.Zero, 0, out reboot)) throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows 未能完成此设备的驱动安装。");
            return reboot;
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }
}
