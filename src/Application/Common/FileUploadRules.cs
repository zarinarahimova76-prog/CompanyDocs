namespace CompanyDocs.Application.Common;

/// <summary>Проверка загружаемого файла: расширение из белого списка, MIME type, размер и сигнатура содержимого.</summary>
public static class FileUploadRules
{
    const string Ole = "OLE";
    const string Zip = "ZIP";

    // расширение -> (допустимые MIME, тип сигнатуры)
    static readonly Dictionary<string, (string[] Mime, string Signature)> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = (["application/pdf"], "PDF"),
        [".png"] = (["image/png"], "PNG"),
        [".jpg"] = (["image/jpeg"], "JPG"),
        [".jpeg"] = (["image/jpeg"], "JPG"),
        [".docx"] = (["application/vnd.openxmlformats-officedocument.wordprocessingml.document"], Zip),
        [".xlsx"] = (["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"], Zip),
        [".pptx"] = (["application/vnd.openxmlformats-officedocument.presentationml.presentation"], Zip),
        [".odt"] = (["application/vnd.oasis.opendocument.text"], Zip),
        [".ods"] = (["application/vnd.oasis.opendocument.spreadsheet"], Zip),
        [".doc"] = (["application/msword"], Ole),
        [".xls"] = (["application/vnd.ms-excel"], Ole),
        [".ppt"] = (["application/vnd.ms-powerpoint"], Ole),
        [".txt"] = (["text/plain"], "TEXT"),
        [".csv"] = (["text/csv", "application/vnd.ms-excel", "text/plain"], "TEXT"),
    };

    public static IReadOnlyCollection<string> AllowedExtensions => Allowed.Keys;

    /// <summary>Безопасное имя для показа пользователю: без пути, управляющих символов и с ограничением длины.</summary>
    public static string SanitizeDisplayName(string fileName)
    {
        var name = Path.GetFileName(fileName.Replace('\\', '/'));
        name = new string(name.Where(c => !char.IsControl(c) && c is not ('"' or '<' or '>' or '|' or ':' or '*' or '?')).ToArray()).Trim();
        if (name.Length > 200) name = name[^200..];
        return name;
    }

    public static IReadOnlyList<string> Validate(string fileName, string contentType, long length, ReadOnlySpan<byte> header, long maxBytes)
    {
        var errors = new List<string>();
        if (length <= 0) errors.Add("Файл пуст.");
        if (length > maxBytes) errors.Add($"Файл больше допустимого размера ({maxBytes / 1024 / 1024} МБ).");

        var name = SanitizeDisplayName(fileName);
        var ext = Path.GetExtension(name);
        if (name.Length == 0 || ext.Length == 0 || !Allowed.TryGetValue(ext, out var rule))
        {
            errors.Add("Недопустимое расширение файла. Разрешены: " + string.Join(", ", Allowed.Keys.Order()) + ".");
            return errors;
        }
        if (!rule.Mime.Contains(contentType?.Split(';')[0].Trim() ?? "", StringComparer.OrdinalIgnoreCase))
            errors.Add($"MIME type '{contentType}' не соответствует расширению {ext}.");
        if (length > 0 && !SignatureMatches(rule.Signature, header))
            errors.Add("Содержимое файла не соответствует его расширению.");
        return errors;
    }

    static bool SignatureMatches(string kind, ReadOnlySpan<byte> h) => kind switch
    {
        "PDF" => h.StartsWith("%PDF-"u8),
        "PNG" => h.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47 }),
        "JPG" => h.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }),
        Zip => h.StartsWith(new byte[] { 0x50, 0x4B, 0x03, 0x04 }),
        Ole => h.StartsWith(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }),
        "TEXT" => !h.Contains((byte)0) && !h.StartsWith("MZ"u8) && !h.StartsWith("\u007fELF"u8), // не бинарный и не исполняемый
        _ => false,
    };
}
