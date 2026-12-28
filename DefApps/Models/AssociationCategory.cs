using Wpf.Ui.Controls;

namespace DefApps.Models;

public enum AssociationCategory
{
    All,
    Browser,
    Image,
    Video,
    Audio,
    Document,
    Archive,
    TextCode,
    Other,
    Custom
}

public static class AssociationCategoryExtensions
{
    public static string GetDisplayName(this AssociationCategory category) => category switch
    {
        AssociationCategory.All => "全部",
        AssociationCategory.Browser => "浏览器",
        AssociationCategory.Image => "图片",
        AssociationCategory.Video => "视频",
        AssociationCategory.Audio => "音频",
        AssociationCategory.Document => "文档",
        AssociationCategory.Archive => "压缩包",
        AssociationCategory.TextCode => "文本与代码",
        AssociationCategory.Other => "其他与冷门",
        AssociationCategory.Custom => "自定义",
        _ => category.ToString()
    };

    public static SymbolRegular GetIcon(this AssociationCategory category) => category switch
    {
        AssociationCategory.All => SymbolRegular.AppsList24,
        AssociationCategory.Browser => SymbolRegular.Globe24,
        AssociationCategory.Image => SymbolRegular.Image24,
        AssociationCategory.Video => SymbolRegular.Video24,
        AssociationCategory.Audio => SymbolRegular.MusicNote224,
        AssociationCategory.Document => SymbolRegular.DocumentPdf24,
        AssociationCategory.Archive => SymbolRegular.FolderZip24,
        AssociationCategory.TextCode => SymbolRegular.Code24,
        AssociationCategory.Other => SymbolRegular.MoreCircle24,
        AssociationCategory.Custom => SymbolRegular.StarAdd24,
        _ => SymbolRegular.Document24
    };

    public static string? ToPerceivedType(this AssociationCategory category) => category switch
    {
        AssociationCategory.Image => "image",
        AssociationCategory.Video => "video",
        AssociationCategory.Audio => "audio",
        AssociationCategory.TextCode => "text",
        AssociationCategory.Document => "document",
        AssociationCategory.Archive => "compressed",
        _ => null
    };
}
