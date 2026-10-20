using System.Runtime.InteropServices;

namespace DesktopQuickAccess;

/// <summary>
/// パス1つ分のシェルの UI オブジェクト(右クリックメニューやドラッグ用のデータ)を取り出す。
/// エクスプローラーが項目に対して使うのと同じものを取得するための共通処理。
/// </summary>
internal static class ShellItem
{
    /// <summary>
    /// <paramref name="path"/> の親フォルダーに、指定したインターフェイスの UI オブジェクトを問い合わせる。
    /// 戻り値は AddRef 済みの COM ポインタなので、呼び出し側で <see cref="Marshal.Release"/> すること。
    /// </summary>
    public static IntPtr GetUIObject(string path, Guid iid, IntPtr hwndOwner)
    {
        IntPtr pidl = IntPtr.Zero;
        IntPtr parentPtr = IntPtr.Zero;
        IShellFolder? parent = null;

        try
        {
            Marshal.ThrowExceptionForHR(SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out _));

            var iidShellFolder = typeof(IShellFolder).GUID;
            Marshal.ThrowExceptionForHR(SHBindToParent(pidl, ref iidShellFolder, out parentPtr, out IntPtr childPidl));
            parent = (IShellFolder)Marshal.GetObjectForIUnknown(parentPtr);

            // 子のPIDLは pidl の内部を指しているので、別に解放してはいけない。
            Marshal.ThrowExceptionForHR(parent.GetUIObjectOf(hwndOwner, 1, [childPidl], ref iid, IntPtr.Zero, out IntPtr result));
            return result;
        }
        finally
        {
            if (parent is not null)
            {
                Marshal.ReleaseComObject(parent);
            }

            if (parentPtr != IntPtr.Zero)
            {
                Marshal.Release(parentPtr);
            }

            if (pidl != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(pidl);
            }
        }
    }

    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
        [PreserveSig] int ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName,
            IntPtr pchEaten, out IntPtr ppidl, IntPtr pdwAttributes);
        [PreserveSig] int EnumObjects(IntPtr hwnd, int grfFlags, out IntPtr ppenumIDList);
        [PreserveSig] int BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
        [PreserveSig] int CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetAttributesOf(uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref uint rgfInOut);
        [PreserveSig] int GetUIObjectOf(IntPtr hwndOwner, uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl,
            ref Guid riid, IntPtr rgfReserved, out IntPtr ppv);
        [PreserveSig] int GetDisplayNameOf(IntPtr pidl, uint uFlags, IntPtr pName);
        [PreserveSig] int SetNameOf(IntPtr hwnd, IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszName,
            uint uFlags, out IntPtr ppidlOut);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);

    [DllImport("shell32.dll")]
    private static extern int SHBindToParent(IntPtr pidl, ref Guid riid, out IntPtr ppv, out IntPtr ppidlLast);
}
