namespace Clothesline.Core;

/// <summary>
/// Classifies a file name into a user-facing badge (label + glyph) so file
/// cards can show what kind of media they carry without exposing paths.
/// Glyphs may repeat across groups of the same family (PDF/文档/电子书 are all
/// documents); the label and cover colour are the differentiators.
/// </summary>
public static class FileKindInfo
{
    public record Badge(string Label, string Glyph);

    private static readonly (string Label, string Glyph, string[] Extensions)[] Groups =
    {
        ("PDF", "\uE8A5", new[] { "pdf" }),
        ("文档", "\uE8A5", new[] { "doc", "docx", "rtf", "odt", "txt", "md", "wps", "log", "ini", "cfg", "conf", "toml", "env", "properties", "pages" }),
        ("表格", "\uE9F9", new[] { "xls", "xlsx", "csv", "ods", "et", "tsv", "dbf", "numbers" }),
        ("演示", "\uE8F3", new[] { "ppt", "pptx", "odp", "dps", "key" }),
        ("图片", "\uEB9F", new[] { "png", "jpg", "jpeg", "gif", "webp", "bmp", "tif", "tiff", "svg", "heic", "heif", "avif", "jfif", "ico", "cur", "tga", "pnm", "pbm", "pgm", "ppm", "cr2", "cr3", "nef", "arw", "dng", "raf", "orf", "rw2" }),
        ("音视频", "\uE8D6", new[] { "mp4", "mov", "avi", "mkv", "webm", "wmv", "flv", "m4v", "mpg", "mpeg", "ts", "m2ts", "3gp", "3g2", "mp3", "wav", "flac", "aac", "ogg", "m4a", "opus", "wma", "mid", "midi", "aiff" }),
        ("压缩包", "\uE8B7", new[] { "zip", "7z", "rar", "tar", "gz", "bz2", "xz", "tgz", "tbz2", "txz", "zst", "lz", "jar" }),
        ("安装包", "\uE896", new[] { "exe", "msi", "msix", "appx", "apk", "msixbundle", "appxbundle", "deb", "rpm", "msp", "mst" }),
        ("代码", "\uE943", new[] { "js", "ts", "jsx", "tsx", "vue", "py", "cs", "java", "c", "cpp", "h", "hpp", "cc", "cxx", "go", "rs", "json", "xml", "html", "htm", "css", "scss", "less", "sql", "sh", "bash", "ps1", "psm1", "bat", "cmd", "lua", "rb", "php", "swift", "kt", "scala", "pl", "m", "r", "jl", "dart", "yml", "yaml", "gradle", "cmake", "asm", "ipynb" }),
        ("电子书", "\uE8A5", new[] { "epub", "mobi", "azw", "azw3", "fb2", "prc" }),
        ("设计", "\uE790", new[] { "psd", "ai", "sketch", "xd", "fig", "xcf", "cdr", "indd" }),
        ("字体", "\uE7C3", new[] { "ttf", "otf", "woff", "woff2", "ttc", "fon" }),
        ("数据", "\uE9F9", new[] { "db", "sqlite", "sqlite3", "db3", "accdb", "mdb", "parquet", "duckdb", "ldf", "ndf", "bak" }),
        ("镜像", "\uE8B7", new[] { "iso", "img", "vhd", "vhdx", "vmdk", "wim", "dmg" }),
        ("3D", "\uE7C3", new[] { "obj", "stl", "fbx", "glb", "gltf", "blend", "dae", "usdz", "3mf" }),
    };

    private static readonly Dictionary<string, Badge> Lookup = BuildLookup();

    /// <summary>Every known group label, in table order; cover palettes must cover these.</summary>
    public static IReadOnlyList<string> KnownLabels { get; } = Groups.Select(g => g.Label).ToList();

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
