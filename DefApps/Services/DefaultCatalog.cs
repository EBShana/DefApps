using System.IO;
using System.Text.Json;
using DefApps.Models;
using Microsoft.Win32;

namespace DefApps.Services;

public sealed record CatalogEntry(
    string Key,
    bool IsProtocol,
    AssociationCategory Category,
    string Description,
    bool IsCustom = false);

public sealed class DefaultCatalog
{
    private static readonly string ConfigDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DefApps");

    private static readonly string ConfigPath = Path.Combine(ConfigDir, "config.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static IReadOnlyList<CatalogEntry> BuiltInEntries { get; } = new List<CatalogEntry>
    {
        // 浏览器与常用协议
        new("http", true, AssociationCategory.Browser, "HTTP 网页链接"),
        new("https", true, AssociationCategory.Browser, "HTTPS 安全网页链接"),
        new(".html", false, AssociationCategory.Browser, "HTML 网页文件"),
        new(".htm", false, AssociationCategory.Browser, "HTM 网页文件"),
        new("mailto", true, AssociationCategory.Browser, "电子邮件协议"),
        new("magnet", true, AssociationCategory.Browser, "磁力链接协议"),
        new("ftp", true, AssociationCategory.Browser, "FTP 文件传输协议"),

        // 图片
        new(".jpg", false, AssociationCategory.Image, "JPEG 图片"),
        new(".jpeg", false, AssociationCategory.Image, "JPEG 图片"),
        new(".png", false, AssociationCategory.Image, "PNG 图片"),
        new(".gif", false, AssociationCategory.Image, "GIF 动图"),
        new(".webp", false, AssociationCategory.Image, "WebP 图片"),
        new(".bmp", false, AssociationCategory.Image, "BMP 位图"),
        new(".svg", false, AssociationCategory.Image, "SVG 矢量图"),
        new(".ico", false, AssociationCategory.Image, "ICO 图标文件"),
        new(".heic", false, AssociationCategory.Image, "HEIC 图片"),
        new(".heif", false, AssociationCategory.Image, "HEIF 图片"),
        new(".avif", false, AssociationCategory.Image, "AVIF 图片"),
        new(".tiff", false, AssociationCategory.Image, "TIFF 图片"),
        new(".tif", false, AssociationCategory.Image, "TIF 图片"),
        new(".psd", false, AssociationCategory.Image, "Photoshop 工程"),
        new(".raw", false, AssociationCategory.Image, "RAW 相机原图"),
        new(".dng", false, AssociationCategory.Image, "DNG 数字底片"),
        new(".jfif", false, AssociationCategory.Image, "JFIF 图片"),
        new(".tga", false, AssociationCategory.Image, "TGA 图像"),

        // 视频
        new(".mp4", false, AssociationCategory.Video, "MP4 视频"),
        new(".mkv", false, AssociationCategory.Video, "MKV 视频"),
        new(".avi", false, AssociationCategory.Video, "AVI 视频"),
        new(".mov", false, AssociationCategory.Video, "MOV 视频"),
        new(".wmv", false, AssociationCategory.Video, "WMV 视频"),
        new(".flv", false, AssociationCategory.Video, "FLV 视频"),
        new(".webm", false, AssociationCategory.Video, "WebM 视频"),
        new(".rmvb", false, AssociationCategory.Video, "RMVB 视频"),
        new(".ts", false, AssociationCategory.Video, "TS 视频流"),
        new(".m2ts", false, AssociationCategory.Video, "M2TS 蓝光视频"),
        new(".mpg", false, AssociationCategory.Video, "MPG 视频"),
        new(".mpeg", false, AssociationCategory.Video, "MPEG 视频"),
        new(".3gp", false, AssociationCategory.Video, "3GP 视频"),
        new(".vob", false, AssociationCategory.Video, "DVD 视频对象"),
        new(".m4v", false, AssociationCategory.Video, "M4V 视频"),
        new(".f4v", false, AssociationCategory.Video, "F4V 视频"),
        new(".ogv", false, AssociationCategory.Video, "OGV 视频"),

        // 音频
        new(".mp3", false, AssociationCategory.Audio, "MP3 音频"),
        new(".flac", false, AssociationCategory.Audio, "FLAC 无损音频"),
        new(".wav", false, AssociationCategory.Audio, "WAV 音频"),
        new(".aac", false, AssociationCategory.Audio, "AAC 音频"),
        new(".m4a", false, AssociationCategory.Audio, "M4A 音频"),
        new(".ogg", false, AssociationCategory.Audio, "OGG 音频"),
        new(".opus", false, AssociationCategory.Audio, "Opus 音频"),
        new(".ape", false, AssociationCategory.Audio, "APE 无损音频"),
        new(".wma", false, AssociationCategory.Audio, "WMA 音频"),
        new(".aiff", false, AssociationCategory.Audio, "AIFF 音频"),
        new(".mid", false, AssociationCategory.Audio, "MIDI 音乐"),
        new(".midi", false, AssociationCategory.Audio, "MIDI 音乐"),

        // 文档
        new(".pdf", false, AssociationCategory.Document, "PDF 文档"),
        new(".doc", false, AssociationCategory.Document, "Word 旧版文档"),
        new(".docx", false, AssociationCategory.Document, "Word 文档"),
        new(".xls", false, AssociationCategory.Document, "Excel 旧版表格"),
        new(".xlsx", false, AssociationCategory.Document, "Excel 表格"),
        new(".ppt", false, AssociationCategory.Document, "PowerPoint 旧版"),
        new(".pptx", false, AssociationCategory.Document, "PowerPoint 演示"),
        new(".wps", false, AssociationCategory.Document, "WPS 文字文档"),
        new(".et", false, AssociationCategory.Document, "WPS 表格"),
        new(".dps", false, AssociationCategory.Document, "WPS 演示"),
        new(".rtf", false, AssociationCategory.Document, "RTF 富文本"),
        new(".odt", false, AssociationCategory.Document, "ODT 文档"),
        new(".ods", false, AssociationCategory.Document, "ODS 表格"),
        new(".odp", false, AssociationCategory.Document, "ODP 演示"),
        new(".epub", false, AssociationCategory.Document, "EPUB 电子书"),
        new(".mobi", false, AssociationCategory.Document, "MOBI 电子书"),
        new(".azw3", false, AssociationCategory.Document, "Kindle 电子书"),
        new(".djvu", false, AssociationCategory.Document, "DjVu 文档"),
        new(".ofd", false, AssociationCategory.Document, "OFD 版式文档"),
        new(".chm", false, AssociationCategory.Document, "CHM 帮助文档"),
        new(".md", false, AssociationCategory.Document, "Markdown 文档"),

        // 压缩包与镜像
        new(".zip", false, AssociationCategory.Archive, "ZIP 压缩包"),
        new(".rar", false, AssociationCategory.Archive, "RAR 压缩包"),
        new(".7z", false, AssociationCategory.Archive, "7-Zip 压缩包"),
        new(".tar", false, AssociationCategory.Archive, "TAR 归档文件"),
        new(".gz", false, AssociationCategory.Archive, "GZip 压缩文件"),
        new(".tgz", false, AssociationCategory.Archive, "TGZ 归档压缩包"),
        new(".bz2", false, AssociationCategory.Archive, "BZ2 压缩文件"),
        new(".xz", false, AssociationCategory.Archive, "XZ 压缩文件"),
        new(".iso", false, AssociationCategory.Archive, "ISO 光盘镜像"),
        new(".cab", false, AssociationCategory.Archive, "CAB 安装包"),
        new(".zst", false, AssociationCategory.Archive, "Zstd 压缩文件"),

        // 文本、字幕与代码
        new(".txt", false, AssociationCategory.TextCode, "纯文本文件"),
        new(".json", false, AssociationCategory.TextCode, "JSON 数据文件"),
        new(".xml", false, AssociationCategory.TextCode, "XML 标记文件"),
        new(".yaml", false, AssociationCategory.TextCode, "YAML 配置文件"),
        new(".yml", false, AssociationCategory.TextCode, "YAML 配置文件"),
        new(".toml", false, AssociationCategory.TextCode, "TOML 配置文件"),
        new(".ini", false, AssociationCategory.TextCode, "INI 配置文件"),
        new(".cfg", false, AssociationCategory.TextCode, "CFG 配置文件"),
        new(".conf", false, AssociationCategory.TextCode, "CONF 配置文件"),
        new(".log", false, AssociationCategory.TextCode, "日志文件"),
        new(".csv", false, AssociationCategory.TextCode, "CSV 表格文本"),
        new(".srt", false, AssociationCategory.TextCode, "SRT 字幕文件"),
        new(".ass", false, AssociationCategory.TextCode, "ASS 特效字幕"),
        new(".py", false, AssociationCategory.TextCode, "Python 脚本"),
        new(".js", false, AssociationCategory.TextCode, "JavaScript 脚本"),
        new(".jsx", false, AssociationCategory.TextCode, "JSX 组件代码"),
        new(".tsx", false, AssociationCategory.TextCode, "TSX 组件代码"),
        new(".cs", false, AssociationCategory.TextCode, "C# 源代码"),
        new(".cpp", false, AssociationCategory.TextCode, "C++ 源代码"),
        new(".c", false, AssociationCategory.TextCode, "C 源代码"),
        new(".h", false, AssociationCategory.TextCode, "C/C++ 头文件"),
        new(".java", false, AssociationCategory.TextCode, "Java 源代码"),
        new(".go", false, AssociationCategory.TextCode, "Go 源代码"),
        new(".rs", false, AssociationCategory.TextCode, "Rust 源代码"),
        new(".sh", false, AssociationCategory.TextCode, "Shell 脚本"),
        new(".ps1", false, AssociationCategory.TextCode, "PowerShell 脚本"),
        new(".bat", false, AssociationCategory.TextCode, "批处理脚本"),
        new(".cmd", false, AssociationCategory.TextCode, "命令脚本"),
        new(".sql", false, AssociationCategory.TextCode, "SQL 脚本"),
        new(".css", false, AssociationCategory.TextCode, "CSS 样式表"),
        new(".vue", false, AssociationCategory.TextCode, "Vue 组件"),
        new(".reg", false, AssociationCategory.TextCode, "注册表脚本"),
        new(".nfo", false, AssociationCategory.TextCode, "NFO 说明文件")
    };

    private sealed class UserConfig
    {
        public List<CustomEntryDto> CustomEntries { get; set; } = new();
    }

    private sealed class CustomEntryDto
    {
        public string Key { get; set; } = string.Empty;
        public bool IsProtocol { get; set; }
        public string Description { get; set; } = string.Empty;
    }

    public static IReadOnlyList<CatalogEntry> LoadAllEntries() => DiscoverAllEntries();

    public static IReadOnlyList<CatalogEntry> DiscoverAllEntries()
    {
        var list = new List<CatalogEntry>(BuiltInEntries);
        var seen = new HashSet<string>(BuiltInEntries.Select(e => e.Key), StringComparer.OrdinalIgnoreCase);

        foreach (var custom in LoadCustomEntries())
        {
            if (seen.Add(custom.Key))
                list.Add(custom);
        }

        // Auto-discover all extensions under HKCU\...\Explorer\FileExts
        var discoveredExtensions = new List<CatalogEntry>();
        try
        {
            using var fileExtsKey = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts", writable: false);
            if (fileExtsKey is not null)
            {
                foreach (string subName in fileExtsKey.GetSubKeyNames())
                {
                    if (!subName.StartsWith('.') || subName.Length < 2)
                        continue;

                    string ext = subName.ToLowerInvariant();
                    if (!seen.Add(ext))
                        continue;

                    var category = ClassifyExtension(ext);
                    string? docName = NativeMethods.QueryAssocString(
                        NativeMethods.ASSOCF.None,
                        NativeMethods.ASSOCSTR.FriendlyDocName,
                        ext);

                    string desc = !string.IsNullOrWhiteSpace(docName) && !docName.StartsWith('@')
                        ? docName
                        : GetDefaultDescription(ext, false);

                    discoveredExtensions.Add(new CatalogEntry(ext, false, category, desc));
                }
            }
        }
        catch
        {
            // Ignore registry enumeration errors
        }

        list.AddRange(discoveredExtensions.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase));

        // Auto-discover URL protocols under HKCU\...\UrlAssociations
        var discoveredProtocols = new List<CatalogEntry>();
        try
        {
            using var urlKey = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations", writable: false);
            if (urlKey is not null)
            {
                foreach (string subName in urlKey.GetSubKeyNames())
                {
                    if (string.IsNullOrWhiteSpace(subName))
                        continue;

                    string proto = subName.Trim().ToLowerInvariant();
                    if (!seen.Add(proto))
                        continue;

                    discoveredProtocols.Add(new CatalogEntry(
                        proto,
                        true,
                        AssociationCategory.Other,
                        GetDefaultDescription(proto, true)));
                }
            }
        }
        catch
        {
            // Ignore registry enumeration errors
        }

        list.AddRange(discoveredProtocols.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase));
        return list;
    }

    private static AssociationCategory ClassifyExtension(string ext)
    {
        try
        {
            using var rk = Registry.ClassesRoot.OpenSubKey(ext, writable: false);
            string? perceived = (rk?.GetValue("PerceivedType") as string)?.Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(perceived))
            {
                return perceived switch
                {
                    "image" => AssociationCategory.Image,
                    "video" => AssociationCategory.Video,
                    "audio" => AssociationCategory.Audio,
                    "text" => AssociationCategory.TextCode,
                    "document" => AssociationCategory.Document,
                    "compressed" => AssociationCategory.Archive,
                    _ => AssociationCategory.Other
                };
            }
        }
        catch
        {
            // Ignore
        }

        return AssociationCategory.Other;
    }

    public static IReadOnlyList<CatalogEntry> LoadCustomEntries()
    {
        try
        {
            if (!File.Exists(ConfigPath))
                return Array.Empty<CatalogEntry>();

            string json = File.ReadAllText(ConfigPath);
            var cfg = JsonSerializer.Deserialize<UserConfig>(json, JsonOptions);
            if (cfg?.CustomEntries is null)
                return Array.Empty<CatalogEntry>();

            return cfg.CustomEntries
                .Where(e => !string.IsNullOrWhiteSpace(e.Key))
                .Select(e => new CatalogEntry(
                    NormalizeKey(e.Key, e.IsProtocol),
                    e.IsProtocol,
                    AssociationCategory.Custom,
                    string.IsNullOrWhiteSpace(e.Description) ? GetDefaultDescription(e.Key, e.IsProtocol) : e.Description,
                    IsCustom: true))
                .ToList();
        }
        catch
        {
            return Array.Empty<CatalogEntry>();
        }
    }

    public static CatalogEntry AddCustomEntry(string rawKey, bool isProtocol, string? description = null)
    {
        string key = NormalizeKey(rawKey, isProtocol);
        string desc = string.IsNullOrWhiteSpace(description)
            ? GetDefaultDescription(key, isProtocol)
            : description.Trim();

        var existing = LoadCustomEntries().ToList();
        var match = existing.FirstOrDefault(e => string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase));
        if (match is not null)
            return match;

        var added = new CatalogEntry(key, isProtocol, AssociationCategory.Custom, desc, IsCustom: true);
        existing.Add(added);
        SaveCustomEntries(existing);
        return added;
    }

    public static void RemoveCustomEntry(string key)
    {
        var existing = LoadCustomEntries()
            .Where(e => !string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase))
            .ToList();
        SaveCustomEntries(existing);
    }

    public static string NormalizeKey(string rawKey, bool isProtocol)
    {
        string k = rawKey.Trim().ToLowerInvariant();
        if (isProtocol)
            return k.TrimEnd(':', '/');

        return k.StartsWith('.') ? k : "." + k;
    }

    public static string GetDefaultDescription(string key, bool isProtocol)
    {
        string clean = key.Trim().TrimStart('.').ToUpperInvariant();
        return isProtocol ? $"{clean} 协议" : $"{clean} 文件";
    }

    private static void SaveCustomEntries(List<CatalogEntry> entries)
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            var cfg = new UserConfig
            {
                CustomEntries = entries.Select(e => new CustomEntryDto
                {
                    Key = e.Key,
                    IsProtocol = e.IsProtocol,
                    Description = e.Description
                }).ToList()
            };
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(cfg, JsonOptions));
        }
        catch
        {
            // Ignore persistence failures gracefully
        }
    }
}
