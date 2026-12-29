using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SessionRestore
{
    /// <summary>
    /// Icons as Explorer shows them. The shell answers for programs, folders and Store
    /// apps alike, and at any size.
    /// </summary>
    internal static class ShellIcons
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int Width, Height; }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(SIZE size, int flags, out IntPtr bitmap);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public int Size, Width, Height;
            public short Planes, BitCount;
            public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out object item);
        [DllImport("gdi32.dll")]
        private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines,
            byte[] bits, ref BITMAPINFOHEADER info, uint usage);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);

        private const int SIIGBF_ICONONLY = 0x4;

        private static readonly Dictionary<string, Image> Cache =
            new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);

        /// <summary>What to ask the shell about for this window, or null when there is nothing.</summary>
        public static string SourceFor(WindowEntry entry)
        {
            if (!string.IsNullOrEmpty(entry.Folder)) return entry.Folder;
            if (entry.IsUwp && !string.IsNullOrEmpty(entry.Aumid)) return "shell:AppsFolder\\" + entry.Aumid;
            return string.IsNullOrEmpty(entry.ExePath) ? null : entry.ExePath;
        }

        /// <summary>Null when the program is gone. Safe to call from a worker thread.</summary>
        public static Image Get(string source, int size)
        {
            if (string.IsNullOrEmpty(source)) return null;
            string key = size + "|" + source;
            lock (Cache)
            {
                Image known;
                if (Cache.TryGetValue(key, out known)) return known;
            }
            Image image = null;
            try { image = Load(source, size); }
            catch (Exception ex) { Log.Warn("no icon for " + source + ": " + ex.Message); }
            lock (Cache) { Cache[key] = image; }
            return image;
        }

        private static Image Load(string source, int size)
        {
            Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
            object raw;
            if (SHCreateItemFromParsingName(source, IntPtr.Zero, ref iid, out raw) != 0 || raw == null) return null;
            try
            {
                SIZE wanted = new SIZE();
                wanted.Width = size;
                wanted.Height = size;
                IntPtr handle;
                if (((IShellItemImageFactory)raw).GetImage(wanted, SIIGBF_ICONONLY, out handle) != 0) return null;
                try { return WithAlpha(handle); }
                finally { DeleteObject(handle); }
            }
            finally { Marshal.ReleaseComObject(raw); }
        }

        /// <summary>Image.FromHbitmap drops transparency, so the pixels are copied by hand.</summary>
        private static Image WithAlpha(IntPtr handle)
        {
            int width, height;
            using (Bitmap probe = Image.FromHbitmap(handle)) { width = probe.Width; height = probe.Height; }

            BITMAPINFOHEADER info = new BITMAPINFOHEADER();
            info.Size = Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            info.Width = width;
            info.Height = -height;                // top row first
            info.Planes = 1;
            info.BitCount = 32;
            byte[] pixels = new byte[width * height * 4];
            IntPtr dc = GetDC(IntPtr.Zero);
            try
            {
                if (GetDIBits(dc, handle, 0, (uint)height, pixels, ref info, 0) == 0) return null;
            }
            finally { ReleaseDC(IntPtr.Zero, dc); }

            // The shell returns some icons with colours already multiplied by alpha and
            // some without. A colour brighter than its alpha gives the second kind away.
            PixelFormat format = PixelFormat.Format32bppPArgb;
            for (int i = 0; i < pixels.Length; i += 4)
                if (pixels[i] > pixels[i + 3] || pixels[i + 1] > pixels[i + 3] || pixels[i + 2] > pixels[i + 3])
                { format = PixelFormat.Format32bppArgb; break; }

            Bitmap result = new Bitmap(width, height, format);
            BitmapData data = result.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, format);
            for (int y = 0; y < height; y++)
                Marshal.Copy(pixels, y * width * 4, new IntPtr(data.Scan0.ToInt64() + y * data.Stride), width * 4);
            result.UnlockBits(data);
            return result;
        }
    }
}
