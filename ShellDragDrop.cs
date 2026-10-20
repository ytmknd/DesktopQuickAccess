using System.Runtime.InteropServices;
using System.Text;
using IComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;
using FORMATETC = System.Runtime.InteropServices.ComTypes.FORMATETC;
using STGMEDIUM = System.Runtime.InteropServices.ComTypes.STGMEDIUM;
using DVASPECT = System.Runtime.InteropServices.ComTypes.DVASPECT;
using TYMED = System.Runtime.InteropServices.ComTypes.TYMED;

namespace DesktopQuickAccess;

/// <summary>
/// エクスプローラーと同じデータでファイルをドラッグする。
/// WinForms の DataObject にファイルパスだけを入れると、ドロップ先によっては
/// 期待どおりに扱われない(Edge にインターネットショートカットを落とすと、
/// ページを開かずに .url の中身がテキストとして表示される)ため、シェルのデータを使う。
/// </summary>
internal static class ShellDragDrop
{
    /// <summary>
    /// ドラッグを行う。シェルのデータを用意できなかった場合は false を返すので、
    /// 呼び出し側で別の方法に切り替えること。
    /// </summary>
    public static bool TryDoDragDrop(string path, IntPtr hwnd, DragDropEffects allowedEffects)
    {
        IComDataObject? data;
        try
        {
            data = CreateDataObject(path, hwnd);
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or IOException)
        {
            return false;
        }

        try
        {
            Application.OleRequired();
            int hr = SHDoDragDrop(hwnd, data, IntPtr.Zero, (int)allowedEffects, out _);
            return hr >= 0;
        }
        finally
        {
            Marshal.ReleaseComObject(data);
        }
    }

    /// <summary>
    /// エクスプローラーがドラッグに使うのと同じデータを作る。
    /// インターネットショートカット(.url)には、ブラウザーがページを開けるよう URL も入れる。
    /// </summary>
    public static IComDataObject CreateDataObject(string path, IntPtr hwnd)
    {
        IntPtr dataPtr = ShellItem.GetUIObject(path, typeof(IComDataObject).GUID, hwnd);
        IComDataObject data;
        try
        {
            data = (IComDataObject)Marshal.GetObjectForIUnknown(dataPtr);
        }
        finally
        {
            Marshal.Release(dataPtr);
        }

        if (string.Equals(Path.GetExtension(path), ".url", StringComparison.OrdinalIgnoreCase) &&
            ReadInternetShortcutUrl(path) is { } url)
        {
            SetGlobalData(data, "UniformResourceLocatorW", Encoding.Unicode.GetBytes(url + "\0"));

            // 古い形式(ANSI)しか読まないアプリ向け。日本語を含む URL でも化けないよう、エスケープ済みの形にする。
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                SetGlobalData(data, "UniformResourceLocator", Encoding.ASCII.GetBytes(uri.AbsoluteUri + "\0"));
            }
        }

        return data;
    }

    private static string? ReadInternetShortcutUrl(string path)
    {
        var buffer = new StringBuilder(8192);
        int length = GetPrivateProfileStringW("InternetShortcut", "URL", "", buffer, buffer.Capacity, path);
        return length > 0 ? buffer.ToString() : null;
    }

    private static void SetGlobalData(IComDataObject data, string format, byte[] bytes)
    {
        IntPtr hGlobal = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)bytes.Length);
        if (hGlobal == IntPtr.Zero)
        {
            throw new OutOfMemoryException();
        }

        try
        {
            IntPtr pointer = GlobalLock(hGlobal);
            Marshal.Copy(bytes, 0, pointer, bytes.Length);
            GlobalUnlock(hGlobal);

            var formatEtc = new FORMATETC
            {
                cfFormat = unchecked((short)RegisterClipboardFormatW(format)),
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                lindex = -1,
                tymed = TYMED.TYMED_HGLOBAL,
            };
            var medium = new STGMEDIUM { tymed = TYMED.TYMED_HGLOBAL, unionmember = hGlobal };

            // release: true でメモリの所有権はデータ側に移る。
            data.SetData(ref formatEtc, ref medium, true);
        }
        catch
        {
            GlobalFree(hGlobal);
            throw;
        }
    }

    private const uint GMEM_MOVEABLE = 0x0002;

    [DllImport("shell32.dll")]
    private static extern int SHDoDragDrop(IntPtr hwnd, IComDataObject pdata, IntPtr pdsrc, int dwEffect, out int pdwEffect);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPrivateProfileStringW(string lpAppName, string lpKeyName, string lpDefault,
        StringBuilder lpReturnedString, int nSize, string lpFileName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormatW(string lpszFormat);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalFree(IntPtr hMem);
}
