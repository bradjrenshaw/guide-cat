#if DEBUG
using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace GuideCat.DevTools
{
    /// <summary>
    /// Dev screenshot of the game window that works while the game is in the background: GDI
    /// <c>PrintWindow(PW_RENDERFULLCONTENT)</c> into a DIB, box-downscaled, PNG-encoded with Unity's
    /// ImageConversion. (Unity's ScreenCapture timed out here, and a desktop BitBlt of a flip-model DirectX
    /// window comes back black.)
    /// </summary>
    internal static unsafe class WindowShot
    {
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);

        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
            public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter;
            public uint biClrUsed, biClrImportant;
        }

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int max);

        // The game's own window (class UnityWndClass). Process.MainWindowHandle can be the BepInEx
        // console window instead, which is how the first captures came back as a log.
        private static IntPtr GameWindow()
        {
            uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            IntPtr found = IntPtr.Zero;
            EnumWindows((h, _) =>
            {
                GetWindowThreadProcessId(h, out uint pid);
                if (pid != me) return true;
                var sb = new System.Text.StringBuilder(64);
                GetClassName(h, sb, sb.Capacity);
                if (sb.ToString() == "UnityWndClass") { found = h; return false; }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);

        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        // A cloaked window is drawn but never reaches the screen, so the person at the computer sees nothing.
        private static void Cloak(IntPtr h, bool on)
        {
            int v = on ? 1 : 0;
            DwmSetWindowAttribute(h, 13, ref v, 4); // DWMWA_CLOAK
        }

        /// <summary>A minimized window draws nothing: bring it up, cloaked and without taking focus. True when
        /// it was minimized (put it back with <see cref="Minimize"/>).</summary>
        public static bool RestoreQuietly()
        {
            IntPtr h = GameWindow();
            if (h == IntPtr.Zero || !IsIconic(h)) return false;
            Cloak(h, true);
            ShowWindow(h, 4); // SW_SHOWNOACTIVATE
            return true;
        }

        public static void Minimize()
        {
            IntPtr h = GameWindow();
            ShowWindow(h, 7); // SW_SHOWMINNOACTIVE
            Cloak(h, false);
        }

        public static string Capture(int maxWidth = 1600)
        {
            IntPtr hwnd = GameWindow();
            if (hwnd == IntPtr.Zero || !GetClientRect(hwnd, out var r)) return "[shot] no window\n";
            int w = r.R - r.L, h = r.B - r.T;
            if (w <= 0 || h <= 0) return "[shot] empty client rect (minimized?)\n";

            IntPtr screenDc = GetDC(IntPtr.Zero), memDc = CreateCompatibleDC(screenDc);
            // Positive height = bottom-up rows, which is the row order Unity textures use.
            var bmi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = h, biPlanes = 1, biBitCount = 32 };
            IntPtr dib = CreateDIBSection(memDc, ref bmi, 0, out IntPtr bits, IntPtr.Zero, 0);
            IntPtr old = SelectObject(memDc, dib);
            try
            {
                if (!PrintWindow(hwnd, memDc, 2)) return "[shot] PrintWindow failed\n";
                int step = Math.Max(1, (w + maxWidth - 1) / maxWidth);
                int ow = w / step, oh = h / step;
                var px = new byte[ow * oh * 4];
                byte* src = (byte*)bits;
                for (int y = 0; y < oh; y++)
                    for (int x = 0; x < ow; x++)
                    {
                        int sr = 0, sg = 0, sb = 0;
                        for (int dy = 0; dy < step; dy++)
                        {
                            byte* row = src + ((y * step + dy) * w + x * step) * 4;
                            for (int dx = 0; dx < step; dx++) { sb += row[dx * 4]; sg += row[dx * 4 + 1]; sr += row[dx * 4 + 2]; }
                        }
                        int n = step * step, o = (y * ow + x) * 4;
                        px[o] = (byte)(sr / n); px[o + 1] = (byte)(sg / n); px[o + 2] = (byte)(sb / n); px[o + 3] = 255;
                    }
                var tex = new Texture2D(ow, oh, TextureFormat.RGBA32, false);
                tex.LoadRawTextureData(px);
                var png = ImageConversion.EncodeToPNG(tex);
                UnityEngine.Object.Destroy(tex);
                string path = Path.Combine(Path.GetTempPath(), "guidecat_shot.png");
                File.WriteAllBytes(path, png);
                return path + " (" + w + "x" + h + " -> " + ow + "x" + oh + ")\n";
            }
            finally
            {
                SelectObject(memDc, old); DeleteObject(dib); DeleteDC(memDc); ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }
}
#endif
