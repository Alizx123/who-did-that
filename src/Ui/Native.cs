using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using WhoDidThat.Recorder;

namespace WhoDidThat.Ui;

static class Native
{
    delegate bool EachWindow(nint h, nint x);
    struct SIZE { public int W, H; }
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out nint bitmap); }

    [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32.dll")] static extern bool EnumWindows(EachWindow f, nint x);
    [DllImport("user32.dll", SetLastError = true)] static extern bool PostMessageW(nint h, uint m, nint w, nint l);
    [DllImport("user32.dll")] static extern nint GetWindow(nint h, uint what);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint h);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, nint bind, ref Guid id, out IShellItemImageFactory item);

    /// <summary>The program's own icon, large.</summary>
    public static BitmapSource Icon(string path)
    {
        if (path == null || !File.Exists(path)) return null;
        var id = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, 0, ref id, out var item) != 0 || item.GetImage(new SIZE { W = 128, H = 128 }, 4, out var bmp) != 0) return null;
        try { var s = Imaging.CreateBitmapSourceFromHBitmap(bmp, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); s.Freeze(); return s; }
        finally { DeleteObject(bmp); }
    }

    public static List<int> Running(string path) => Win.Processes().Values.Where(p => string.Equals(p.Name, Path.GetFileNameWithoutExtension(path), StringComparison.OrdinalIgnoreCase) && string.Equals(Win.PathOf(p.Pid), path, StringComparison.OrdinalIgnoreCase)).Select(p => p.Pid).ToList();

    // Many programs hang their main window on a hidden one, so only a visible owner makes it a dialog.
    /// <summary>The same as clicking the X on each window. The program may still ask to save, or say no.</summary>
    public static (int Asked, int Refused) AskToClose(ICollection<int> pids)
    {
        int asked = 0, refused = 0;
        EnumWindows((h, _) =>
        {
            if (pids.Contains(Win.Pid(h)) && Win.IsWindowVisible(h) && !Win.IsWindowVisible(GetWindow(h, 4))) { if (PostMessageW(h, 0x10, 0, 0)) asked++; else refused++; }
            return true;
        }, 0);
        return (asked, refused);
    }
}
