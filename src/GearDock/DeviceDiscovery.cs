using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace GearDock;

internal static class DeviceDiscovery
{
    private const uint Present = 0x100;
    private const uint Success = 0;
    private const uint BufferSmall = 0x1A;
    private const uint PropertyString = 0x12;
    private const uint PropertyGuid = 0x0D;
    private const int MaxInstanceId = 200;

    private static readonly Guid SystemContainer = new("00000000-0000-0000-FFFF-FFFFFFFFFFFF");
    private static readonly PropertyKey ContainerId = new(new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), 2);
    private static readonly PropertyKey BusDescription = new(new Guid("540B947E-8B40-45BC-A8A2-6A0B894CBDA2"), 4);
    private static readonly PropertyKey FriendlyName = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);
    private static readonly PropertyKey Description = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 2);
    private static readonly Regex VendorProduct = new(@"(?:^|[\\&_])VID(?:_|&(?:0002)?)(1532|1038)(?:&|_)PID(?:_|&)([0-9A-F]{4})(?=&|\\|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex HidCollection = new(@"&COL[0-9A-F]{2}(?=\\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static IReadOnlyList<DeviceInfo> Scan()
    {
        var devices = new Dictionary<string, (DeviceInfo Device, int NamePriority)>(StringComparer.OrdinalIgnoreCase);
        var usbRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = ReadPresentIds();

        foreach (string instanceId in ids)
        {
            if (instanceId.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase)
                && !instanceId.Contains("&MI_", StringComparison.OrdinalIgnoreCase)
                && VendorProduct.IsMatch(instanceId))
                usbRoots.Add(instanceId);
        }

        foreach (string instanceId in ids)
        {
            var match = VendorProduct.Match(instanceId);
            if (!match.Success || instanceId.StartsWith(@"SWD\", StringComparison.OrdinalIgnoreCase)
                || CM_Locate_DevNodeW(out uint node, instanceId, 0) != Success)
                continue;

            bool isUsbRoot = usbRoots.Contains(instanceId);
            if (!isUsbRoot && (instanceId.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase)
                || HasUsbRootAncestor(node, usbRoots)))
                continue;

            string brand = match.Groups[1].Value == "1038" ? "SteelSeries" : "Razer";
            string product = match.Groups[2].Value.ToUpperInvariant();
            if (brand == "Razer" && product is "00C0" or "00C1")
            {
                devices["viper"] = (new("viper", "VIPER V3 PRO"), int.MaxValue);
                continue;
            }

            string physicalId = ReadContainer(node) is Guid container
                ? container.ToString("D")
                : HidCollection.Replace(instanceId, "").ToUpperInvariant();

            string? busName = ReadName(node, BusDescription);
            string? driverName = busName is null ? ReadName(node, FriendlyName) ?? ReadName(node, Description) : null;
            int priority = (busName is not null ? 4 : driverName is not null ? 2 : 0) + (isUsbRoot ? 1 : 0);
            string key = $"{brand}:{physicalId}";
            if (!devices.TryGetValue(key, out var existing) || existing.NamePriority < priority)
                devices[key] = (new($"{brand.ToLowerInvariant()}:{product}:{physicalId}",
                    busName ?? driverName ?? $"{brand} · PID {product}"), priority);
        }

        return devices.Values.Select(entry => entry.Device).Concat(Sony.DualSenseAdapter.Scan()).DistinctBy(d => d.Id)
            .OrderBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(device => device.Id, StringComparer.Ordinal).ToArray();
    }

    private static string[] ReadPresentIds()
    {
        uint result = BufferSmall;
        // A device arriving between the size and list calls can make the buffer too small.
        for (int attempt = 0; attempt < 3; attempt++)
        {
            result = CM_Get_Device_ID_List_SizeW(out uint size, null, Present);
            if (result != Success)
                break;
            var buffer = new char[size];
            result = CM_Get_Device_ID_ListW(null, buffer, size, Present);
            if (result == Success)
                return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
            if (result != BufferSmall)
                break;
        }
        throw new Win32Exception(
            (int)CM_MapCrToWin32Err(result, 31), $"Windows PnP enumeration failed (CONFIGRET 0x{result:X}).");
    }

    private static bool HasUsbRootAncestor(uint node, HashSet<string> usbRoots)
    {
        if (usbRoots.Count == 0)
            return false;

        var id = new StringBuilder(MaxInstanceId);
        while (CM_Get_Parent(out uint parent, node, 0) == Success)
        {
            if (CM_Get_Device_IDW(parent, id, MaxInstanceId, 0) == Success && usbRoots.Contains(id.ToString()))
                return true;
            node = parent;
        }
        return false;
    }

    internal static Guid? HidContainer(string path)
    {
        // HID interface paths encode the PnP instance ID before the interface class GUID.
        if (!path.StartsWith(@"\\?\", StringComparison.Ordinal)) return null;
        var parts = path[4..].Split('#', 4);
        if (parts.Length != 4) return null;
        string id = string.Join('\\', parts, 0, 3);
        return CM_Locate_DevNodeW(out uint node, id, 0) == Success ? ReadContainer(node) : null;
    }

    private static Guid? ReadContainer(uint node)
    {
        var bytes = new byte[16];
        uint size = (uint)bytes.Length;
        if (CM_Get_DevNode_PropertyW(node, in ContainerId, out uint type, bytes, ref size, 0) != Success
            || type != PropertyGuid || size != bytes.Length)
            return null;
        var container = new Guid(bytes);
        return container != Guid.Empty && container != SystemContainer ? container : null;
    }

    private static string? ReadName(uint node, PropertyKey key)
    {
        var bytes = new byte[512];
        uint size = (uint)bytes.Length;
        if (CM_Get_DevNode_PropertyW(node, in key, out uint type, bytes, ref size, 0) != Success
            || type != PropertyString || size > bytes.Length)
            return null;
        string name = Encoding.Unicode.GetString(bytes, 0, (int)size).TrimEnd('\0').Trim();
        return name.Length == 0 ? null : name;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct PropertyKey(Guid format, uint property)
    {
        public readonly Guid Format = format;
        public readonly uint Property = property;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_ID_List_SizeW(out uint length, string? filter, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_ID_ListW(string? filter, [Out] char[] buffer, uint length, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Locate_DevNodeW(out uint node, string instanceId, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_IDW(uint node, StringBuilder instanceId, int length, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Get_Parent(out uint parent, uint node, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Get_DevNode_PropertyW(uint node, in PropertyKey key, out uint type,
        [Out] byte[] buffer, ref uint length, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_MapCrToWin32Err(uint configResult, uint defaultError);
}
