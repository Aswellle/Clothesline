namespace Clothesline.Core;

/// <summary>
/// Classifies a file name into a user-facing badge (label + glyph) so file
/// cards can show what kind of media they carry without exposing paths.
/// </summary>
public static class FileKindInfo
{
    public record Badge(string Label, string Glyph);

    private static readonly (string Label, string Glyph, string[] Extensions)[] Groups =
    {
        ("PDF", "\uE8A5", new[] { "pdf" }),
        ("文档", "\uE8A5", new[] { "doc", "docx", "rtf", "odt", "txt", "md", "wps" }),
        ("表格", "\uE9F9", new[] { "xls", "xlsx", "csv", "ods", "et" }),
        ("演示", "\uE8F3", new[] { "ppt", "pptx", "odp", "dps" }),
        ("图片", "\uEB9F", new[] { "png", "jpg", "jpeg", "gif", "webp", "bmp", "tif", "tiff", "svg", "heic" }),
        ("音视频", "\uE8D6", new[] { "mp4", "mov", "avi", "mkv", "webm", "wmv", "flv", "mp3", "wav", "flac", "aac", "ogg", "m4a" }),
        ("压缩包", "\uE8B7", new[] { "zip", "7z", "rar", "tar", "gz", "bz2", "xz" }),
        ("安装包", "\uE896", new[] { "exe", "msi", "msix", "appx", "apk" }),
        ("代码", "\uE943", new[] { "js", "ts", "py", "cs", "java", "c", "cpp", "h", "go", "rs", "json", "xml", "html", "css", "sql", "sh", "ps1", "yml", "yaml" }),
    };

    private static readonly Dictionary<string, Badge> Lookup = BuildLookup();

    private static Dictionary<string, Badge> BuildLookup()
    {
        var map = new Dictionary<string, Badge>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in Groups)
        {
            foreach (var ext in group.Extensions)
            {
                map[ext] = new Badge(group.Label, group.Glyph);
            }
        }

        return map;
    }

    /// <summary>Badge for a file name; unknown extensions fall back to a generic file badge.</summary>
    public static Badge FromName(string fileName)
    {
        var name = fileName.TrimEnd();
        var dot = name.LastIndexOf('.');
        if (dot >= 0 && dot < name.Length - 1)
        {
            var ext = name[(dot + 1)..];
            if (Lookup.TryGetValue(ext, out var badge))
            {
                return badge;
            }
        }

        return new Badge("文件", "\uE7C3");
    }
}
