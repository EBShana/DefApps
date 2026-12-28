using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DefApps.Services;

public static class IconExtractor
{
    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? GetIcon(string? iconSpec, string? executablePath)
    {
        string cacheKey = $"{iconSpec ?? ""}|{executablePath ?? ""}";
        if (cacheKey == "|")
            return null;

        return Cache.GetOrAdd(cacheKey, _ => ExtractCore(iconSpec, executablePath));
    }

    public static void ClearCache() => Cache.Clear();

    private static ImageSource? ExtractCore(string? iconSpec, string? executablePath)
    {
        if (!string.IsNullOrWhiteSpace(iconSpec))
        {
            var (path, index) = ParseIconLocation(iconSpec);
            if (!string.IsNullOrWhiteSpace(path))
            {
                var fromSpec = ExtractFromFile(path, index);
                if (fromSpec is not null)
                    return fromSpec;
            }
        }

        if (!string.IsNullOrWhiteSpace(executablePath))
        {
            string expandedExe = Environment.ExpandEnvironmentVariables(executablePath.Trim().Trim('"'));
            var fromExe = ExtractViaShell(expandedExe);
            if (fromExe is not null)
                return fromExe;

            var fromExeIcon = ExtractFromFile(expandedExe, 0);
            if (fromExeIcon is not null)
                return fromExeIcon;
        }

        return null;
    }

    private static (string? Path, int Index) ParseIconLocation(string raw)
    {
        string s = Environment.ExpandEnvironmentVariables(raw.Trim());
        if (string.IsNullOrEmpty(s))
            return (null, 0);

        // Skip indirect resource strings like @%SystemRoot%\...
        if (s.StartsWith('@'))
            s = s[1..].Trim();

        int index = 0;
        int comma = s.LastIndexOf(',');
        if (comma > 0 && int.TryParse(s[(comma + 1)..].Trim().Trim('"'), out int parsedIndex))
        {
            index = parsedIndex;
            s = s[..comma].Trim();
        }

        s = s.Trim('"');
        if (string.IsNullOrEmpty(s))
            return (null, 0);

        // Handle relative system DLL/EXE names like shell32.dll
        if (!Path.IsPathRooted(s))
        {
            string sysPath = Path.Combine(Environment.SystemDirectory, s);
            if (File.Exists(sysPath))
                s = sysPath;
        }

        return (s, index);
    }

    private static ImageSource? ExtractFromFile(string path, int index)
    {
        if (!File.Exists(path))
            return null;

        // Direct .ico file
        if (path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var uri = new Uri(path, UriKind.Absolute);
                var decoder = BitmapDecoder.Create(uri, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var best = decoder.Frames
                    .OrderByDescending(f => f.PixelWidth >= 32 ? 1 : 0)
                    .ThenBy(f => Math.Abs(f.PixelWidth - 32))
                    .FirstOrDefault();
                if (best is not null)
                {
                    var frozen = best.CloneCurrentValue();
                    frozen.Freeze();
                    return frozen;
                }
            }
            catch
            {
                // Fall back to shell extraction
            }
        }

        try
        {
            var large = new IntPtr[1];
            var small = new IntPtr[1];
            uint count = NativeMethods.ExtractIconExW(path, index, large, small, 1);
            IntPtr hIcon = IntPtr.Zero;
            if (count > 0)
            {
                if (large[0] != IntPtr.Zero)
                    hIcon = large[0];
                else if (small[0] != IntPtr.Zero)
                    hIcon = small[0];
            }

            try
            {
                if (hIcon != IntPtr.Zero)
                    return HIconToImageSource(hIcon);
            }
            finally
            {
                if (large[0] != IntPtr.Zero)
                    NativeMethods.DestroyIcon(large[0]);
                if (small[0] != IntPtr.Zero)
                    NativeMethods.DestroyIcon(small[0]);
            }
        }
        catch
        {
            // Ignore icon extraction errors
        }

        return null;
    }

    private static ImageSource? ExtractViaShell(string path)
    {
        if (!File.Exists(path))
            return null;

        try
        {
            var shinfo = new NativeMethods.SHFILEINFO();
            IntPtr res = NativeMethods.SHGetFileInfoW(
                path,
                0,
                ref shinfo,
                (uint)Marshal.SizeOf<NativeMethods.SHFILEINFO>(),
                NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON);

            if (res == IntPtr.Zero || shinfo.hIcon == IntPtr.Zero)
                return null;

            try
            {
                return HIconToImageSource(shinfo.hIcon);
            }
            finally
            {
                NativeMethods.DestroyIcon(shinfo.hIcon);
            }
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? HIconToImageSource(IntPtr hIcon)
    {
        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(32, 32));
            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
    }
}
