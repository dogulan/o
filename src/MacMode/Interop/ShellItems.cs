using System.Runtime.InteropServices;

namespace MacMode.Interop;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct PROPERTYKEY(string g, uint p) { public Guid fmtid = new(g); public uint pid = p; }

[ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItem
{
    [PreserveSig] int BindToHandler(IntPtr bc, ref Guid bhid, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? ppv);
    [PreserveSig] int GetParent(out IShellItem? p);
    [PreserveSig] int GetDisplayName(uint sigdn, out IntPtr name);
    [PreserveSig] int GetAttributes(uint mask, out uint attr);
    [PreserveSig] int Compare(IShellItem o, uint hint, out int order);
}

[ComImport, Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItem2 // : IShellItem
{
    void _BindToHandler(); void _GetParent(); void _GetDisplayName(); void _GetAttributes(); void _Compare();
    void _GetPropertyStore(); void _GetPropertyStoreWithCreateObject(); void _GetPropertyStoreForKeys();
    void _GetPropertyDescriptionList(); void _Update(); void _GetProperty(); void _GetCLSID(); void _GetFileTime(); void _GetInt32();
    [PreserveSig] int GetString(ref PROPERTYKEY key, out IntPtr s);
}

[ComImport, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItemArray
{
    [PreserveSig] int BindToHandler(IntPtr bc, ref Guid bhid, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? ppv);
    void _GetPropertyStore(); void _GetPropertyDescriptionList(); void _GetAttributes();
    [PreserveSig] int GetCount(out uint n);
    [PreserveSig] int GetItemAt(uint i, out IShellItem? item);
}

[ComImport, Guid("70629033-E363-4A28-A567-0DB78006E6D7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IEnumShellItems
{
    [PreserveSig] int Next(uint n, out IShellItem? item, out uint fetched);
}

[StructLayout(LayoutKind.Sequential)] internal struct SIZE { public int cx, cy; }

[ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItemImageFactory
{
    [PreserveSig] int GetImage(SIZE size, uint flags, out IntPtr hbmp);
}

[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPropertyStore
{
    [PreserveSig] int GetCount(out uint n);
    [PreserveSig] int GetAt(uint i, out PROPERTYKEY k);
    [PreserveSig] int GetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
}

[StructLayout(LayoutKind.Sequential)] internal struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p, p2; }

internal static class ShellItems
{
    public static readonly PROPERTYKEY PKEY_Aumid = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3", 5);
    public static readonly PROPERTYKEY PKEY_LinkTarget = new("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25", 2);

    [DllImport("shell32", CharSet = CharSet.Unicode)] private static extern int SHCreateItemFromParsingName(string path, IntPtr bc, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object? item);
    [DllImport("shell32", CharSet = CharSet.Unicode)] private static extern int SHParseDisplayName(string name, IntPtr bc, out IntPtr pidl, uint a, out uint b);
    [DllImport("shell32")] private static extern int SHCreateShellItemArrayFromIDLists(uint n, IntPtr[] pidls, out IShellItemArray? items);
    [DllImport("shell32")] private static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, out IPropertyStore? ps);
    [DllImport("ole32")] private static extern int PropVariantClear(ref PROPVARIANT v);

    public static IShellItem? Parse(string path)
    {
        var iid = typeof(IShellItem).GUID;
        return SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var o) == 0 ? o as IShellItem : null;
    }

    public static string? Name(IShellItem i, uint sigdn) => i.GetDisplayName(sigdn, out var p) == 0 ? Take(p) : null;

    public static string? Property(IShellItem i, PROPERTYKEY key) =>
        i is IShellItem2 i2 && i2.GetString(ref key, out var p) == 0 ? Take(p) : null;

    private static string? Take(IntPtr p)
    {
        if (p == IntPtr.Zero) return null;
        try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
    }

    public static IEnumerable<IShellItem> Children(string folder)
    {
        if (Parse(folder) is not { } root) yield break;
        var bhid = new Guid("94F60519-2850-4924-AA5A-D15E84868039"); // BHID_EnumItems
        var iid = typeof(IEnumShellItems).GUID;
        if (root.BindToHandler(IntPtr.Zero, ref bhid, ref iid, out var o) != 0 || o is not IEnumShellItems e) yield break;
        while (e.Next(1, out var item, out var n) == 0 && n == 1 && item != null) yield return item;
    }

    public static List<string> Paths(IShellItemArray items)
    {
        var list = new List<string>();
        if (items.GetCount(out var n) != 0) return list;
        for (uint i = 0; i < n; i++)
            if (items.GetItemAt(i, out var it) == 0 && it != null && Name(it, 0x80058000) is { } p) list.Add(p);
        return list;
    }

    public static IShellItemArray? FromPaths(IEnumerable<string> paths)
    {
        var pidls = new List<IntPtr>();
        try
        {
            foreach (var p in paths) if (SHParseDisplayName(p, IntPtr.Zero, out var id, 0, out _) == 0) pidls.Add(id);
            return pidls.Count > 0 && SHCreateShellItemArrayFromIDLists((uint)pidls.Count, [.. pidls], out var a) == 0 ? a : null;
        }
        finally { pidls.ForEach(Marshal.FreeCoTaskMem); }
    }

    /// <summary>Pencerenin açıkça atanmış AppUserModelID değeri.</summary>
    public static string? WindowAumid(IntPtr hwnd)
    {
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var ps) != 0 || ps == null) return null;
        var v = new PROPVARIANT();
        try
        {
            var key = PKEY_Aumid;
            return ps.GetValue(ref key, ref v) == 0 && v.vt == 31 ? Marshal.PtrToStringUni(v.p) : null;
        }
        finally { PropVariantClear(ref v); Marshal.ReleaseComObject(ps); }
    }
}
