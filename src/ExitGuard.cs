// Makes sure EnderLink.Terraria.exe does not stay behind after the game window is gone.
//
// Terraria.exe ends when its main loop returns. Here the game runs inside our launcher, so if anything on the way out
// blocks (disposing audio or the graphics device, a native library, a thread that is not a background thread), the
// window is gone but the process keeps running in the background. Once the game is leaving (XNA's Exiting event, or
// the game window no longer exists) we give it a grace period to finish normally, then end the process ourselves.
// The grace period is long enough for anything the game still does on its own (it writes config and player files
// before the window closes; a hosted world is saved by TerrariaServer.exe, a separate process).

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Terraria;

namespace EnderLink
{
    internal static class ExitGuard
    {
        private const int GraceMs = 8000;
        private static IntPtr _hwnd;
        private static int _armed;  // 0 = not yet, 1 = counting down
        private static bool _hooked;

        // main thread, every tick
        public static void Tick()
        {
            if (_hooked || Main.instance == null) return;
            _hooked = true;
            _hwnd = Main.instance.Window.Handle;
            Main.instance.Exiting += (s, e) => Arm("game exiting");
            new Thread(WatchWindow) { IsBackground = true, Name = "EnderLink exit guard" }.Start();
        }

        // the launcher calls this once the game's Main has returned
        public static void Arm(string why)
        {
            if (Interlocked.Exchange(ref _armed, 1) != 0) return;
            Link.Log(why + ", process ends in " + GraceMs / 1000 + " s at the latest");
            new Thread(() =>
            {
                Thread.Sleep(GraceMs);
                try { Link.Log("still running " + GraceMs / 1000 + " s after the game closed: ending the process"); } catch { }
                Process.GetCurrentProcess().Kill();
            }) { IsBackground = true, Name = "EnderLink exit timer" }.Start();
        }

        private static void WatchWindow()
        {
            while (true)
            {
                Thread.Sleep(1000);
                if (_hwnd != IntPtr.Zero && !IsWindow(_hwnd))
                {
                    Arm("game window closed");
                    return;
                }
            }
        }

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);
    }
}
