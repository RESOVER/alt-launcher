// The parts that talk to Windows: other windows and separate desktops.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Native
{
    public static readonly bool IsWindows = Environment.OSVersion.Platform == PlatformID.Win32NT;

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int how);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);
    delegate bool EnumProc(IntPtr window, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr l);

    public static void MakeSharp() { if (IsWindows) SetProcessDPIAware(); }
    public static void Focus(IntPtr window) { if (IsWindows) SetForegroundWindow(window); }
    public static void AskToClose(IntPtr window) { PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero); }
    public static bool StillOpen(IntPtr window) { return IsWindow(window) && IsWindowVisible(window); }

    public static void DarkTitle(IntPtr window)
    {
        int yes = 1;
        if (IsWindows) try { DwmSetWindowAttribute(window, 20, ref yes, 4); } catch (DllNotFoundException) { }
    }

    public static void Place(IntPtr window, Rectangle r)
    {
        ShowWindowAsync(window, 9);   // Out of maximized, or the size won't stick.
        SetWindowPos(window, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x4014);
    }

    public static List<KeyValuePair<IntPtr, uint>> VisibleWindows(Func<uint, bool> wanted)
    {
        var found = new List<KeyValuePair<IntPtr, uint>>();
        EnumWindows((window, l) =>
        {
            uint process;
            GetWindowThreadProcessId(window, out process);
            if (wanted(process) && IsWindowVisible(window) && GetWindowTextLength(window) > 0)
                found.Add(new KeyValuePair<IntPtr, uint>(window, process));
            return true;
        }, IntPtr.Zero);
        return found;
    }

    // Presses Windows + Ctrl + key, the normal shortcuts for desktops.
    public static void DesktopShortcut(Keys key)
    {
        if (!IsWindows) return;
        keybd_event((byte)Keys.LWin, 0, 1, UIntPtr.Zero);
        keybd_event((byte)Keys.ControlKey, 0, 0, UIntPtr.Zero);
        keybd_event((byte)key, 0, 0, UIntPtr.Zero);
        keybd_event((byte)key, 0, 2, UIntPtr.Zero);
        keybd_event((byte)Keys.ControlKey, 0, 2, UIntPtr.Zero);
        keybd_event((byte)Keys.LWin, 0, 1 | 2, UIntPtr.Zero);
    }
}

[ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IVirtualDesktopManager
{
    [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr window, out int onCurrent);
    [PreserveSig] int GetWindowDesktopId(IntPtr window, out Guid desktop);
    [PreserveSig] int MoveWindowToDesktop(IntPtr window, ref Guid desktop);
}

static class Desktops
{
    static IVirtualDesktopManager manager;
    static bool tried;
    public static bool Off;   // For tests that only look at the app itself.

    static IVirtualDesktopManager Manager
    {
        get
        {
            if (!tried && Native.IsWindows)
                try
                {
                    tried = true;
                    manager = (IVirtualDesktopManager)Activator.CreateInstance(
                        Type.GetTypeFromCLSID(new Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a")));
                }
                catch (Exception) { }
            return Off ? null : manager;
        }
    }

    public static bool Supported { get { return Manager != null; } }

    public static bool OnCurrent(IntPtr window)
    {
        int yes;
        return Manager != null && Manager.IsWindowOnCurrentVirtualDesktop(window, out yes) == 0 && yes != 0;
    }

    public static Guid Of(IntPtr window)
    {
        Guid id;
        return Manager != null && Manager.GetWindowDesktopId(window, out id) == 0 ? id : Guid.Empty;
    }

    // Windows only allows this for an app's own windows.
    public static bool Move(IntPtr window, Guid desktop)
    {
        return Manager != null && desktop != Guid.Empty && Manager.MoveWindowToDesktop(window, ref desktop) == 0;
    }
}
