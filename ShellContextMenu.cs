using System.Runtime.InteropServices;

namespace DesktopQuickAccess;

/// <summary>
/// エクスプローラーと同じ右クリックメニュー(シェルのコンテキストメニュー)を表示する。
/// 「プログラムから開く」「送る」「プロパティ」などをそのまま使えるようにするため、
/// 自前でメニューを作らずにシェルの IContextMenu を呼び出している。
/// </summary>
internal static class ShellContextMenu
{
    // メニューのオーナーになる隠しウィンドウ。「送る」などのサブメニューは
    // オーナーに届くメニューメッセージを IContextMenu2/3 へ転送しないと中身が空になるため、
    // メッセージを受け取れる自前のウィンドウを使う。
    private static MenuOwnerWindow? s_owner;

    public static void Show(string path, Point screenPoint)
    {
        s_owner ??= new MenuOwnerWindow();

        IntPtr contextMenuPtr = IntPtr.Zero;
        IntPtr hMenu = IntPtr.Zero;
        IContextMenu? contextMenu = null;

        try
        {
            contextMenuPtr = ShellItem.GetUIObject(path, typeof(IContextMenu).GUID, s_owner.Handle);
            contextMenu = (IContextMenu)Marshal.GetObjectForIUnknown(contextMenuPtr);

            hMenu = CreatePopupMenu();

            // CMF_CANRENAME は付けない。フォルダービューの外では「名前の変更」を選んでも何も起きないため。
            uint flags = CMF_NORMAL;
            if ((Control.ModifierKeys & Keys.Shift) != 0)
            {
                flags |= CMF_EXTENDEDVERBS;
            }

            int hr = contextMenu.QueryContextMenu(hMenu, 0, FirstCommandId, LastCommandId, flags);
            Marshal.ThrowExceptionForHR(hr);

            s_owner.ActiveMenu = contextMenu;

            // オーナーを前面にしておかないと、メニューの外をクリックしても閉じなくなる。
            SetForegroundWindow(s_owner.Handle);
            int command = TrackPopupMenuEx(hMenu, TPM_RETURNCMD | TPM_RIGHTBUTTON,
                screenPoint.X, screenPoint.Y, s_owner.Handle, IntPtr.Zero);
            PostMessage(s_owner.Handle, WM_NULL, IntPtr.Zero, IntPtr.Zero);

            if (command >= FirstCommandId)
            {
                var invoke = new CMINVOKECOMMANDINFOEX
                {
                    cbSize = Marshal.SizeOf<CMINVOKECOMMANDINFOEX>(),
                    fMask = CMIC_MASK_UNICODE | CMIC_MASK_PTINVOKE,
                    hwnd = s_owner.Handle,
                    lpVerb = (IntPtr)(command - FirstCommandId),
                    lpVerbW = (IntPtr)(command - FirstCommandId),
                    nShow = SW_SHOWNORMAL,
                    ptInvoke = new POINT { X = screenPoint.X, Y = screenPoint.Y },
                };
                Marshal.ThrowExceptionForHR(contextMenu.InvokeCommand(ref invoke));
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"右クリックメニューを表示できませんでした:\n{path}\n\n{ex.Message}", "DesktopQuickAccess",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            s_owner.ActiveMenu = null;

            if (hMenu != IntPtr.Zero)
            {
                DestroyMenu(hMenu);
            }

            if (contextMenu is not null)
            {
                Marshal.ReleaseComObject(contextMenu);
            }

            if (contextMenuPtr != IntPtr.Zero)
            {
                Marshal.Release(contextMenuPtr);
            }
        }
    }

    private sealed class MenuOwnerWindow : NativeWindow
    {
        public IContextMenu? ActiveMenu { get; set; }

        public MenuOwnerWindow()
        {
            CreateHandle(new CreateParams());
        }

        protected override void WndProc(ref Message m)
        {
            if (ActiveMenu is not null &&
                m.Msg is WM_INITMENUPOPUP or WM_DRAWITEM or WM_MEASUREITEM or WM_MENUCHAR)
            {
                if (ActiveMenu is IContextMenu3 menu3 &&
                    menu3.HandleMenuMsg2((uint)m.Msg, m.WParam, m.LParam, out IntPtr result) == 0)
                {
                    m.Result = result;
                    return;
                }

                if (ActiveMenu is IContextMenu2 menu2 &&
                    menu2.HandleMenuMsg((uint)m.Msg, m.WParam, m.LParam) == 0)
                {
                    m.Result = IntPtr.Zero;
                    return;
                }
            }

            base.WndProc(ref m);
        }
    }

    // ----- Win32 / COM 定義 -------------------------------------------------

    private const int FirstCommandId = 1;
    private const int LastCommandId = 0x7FFF;

    private const uint CMF_NORMAL = 0x0;
    private const uint CMF_EXTENDEDVERBS = 0x100;

    private const int CMIC_MASK_UNICODE = 0x4000;
    private const int CMIC_MASK_PTINVOKE = 0x20000000;

    private const uint TPM_RIGHTBUTTON = 0x2;
    private const uint TPM_RETURNCMD = 0x100;

    private const int SW_SHOWNORMAL = 1;

    private const int WM_NULL = 0x0000;
    private const int WM_DRAWITEM = 0x002B;
    private const int WM_MEASUREITEM = 0x002C;
    private const int WM_INITMENUPOPUP = 0x0117;
    private const int WM_MENUCHAR = 0x0120;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CMINVOKECOMMANDINFOEX
    {
        public int cbSize;
        public int fMask;
        public IntPtr hwnd;
        public IntPtr lpVerb;
        public IntPtr lpParameters;
        public IntPtr lpDirectory;
        public int nShow;
        public int dwHotKey;
        public IntPtr hIcon;
        public IntPtr lpTitle;
        public IntPtr lpVerbW;
        public IntPtr lpParametersW;
        public IntPtr lpDirectoryW;
        public IntPtr lpTitleW;
        public POINT ptInvoke;
    }

    [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint indexMenu, int idCmdFirst, int idCmdLast, uint uFlags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);
    }

    [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu2
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint indexMenu, int idCmdFirst, int idCmdLast, uint uFlags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);
        [PreserveSig] int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);
    }

    [ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu3
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint indexMenu, int idCmdFirst, int idCmdLast, uint uFlags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);
        [PreserveSig] int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);
        [PreserveSig] int HandleMenuMsg2(uint uMsg, IntPtr wParam, IntPtr lParam, out IntPtr plResult);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern int TrackPopupMenuEx(IntPtr hmenu, uint fuFlags, int x, int y, IntPtr hwnd, IntPtr lptpm);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}
