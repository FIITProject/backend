using System.Text;
using System.Text.Json;

namespace Fiit.Api.Services;

/// <summary>
/// Ноутбук Jupyter (.ipynb, С-5.2) — JSON в UTF-8 формата nbformat 4+ с массивом cells.
/// Содержимое не исполняется ни на сервере, ни у преподавателя: сайт показывает текст, код и картинки-выводы, HTML и скрипты из ноутбука не вставляет.
/// </summary>
public static class NotebookSafety
{
    public const string Extension = ".ipynb";
    public const string ContentType = "application/x-ipynb+json";
    private const int MaxDepth = 64;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Похоже на ноутбук: имя .ipynb или JSON-объект (первый значимый символ — «{»).</summary>
    public static bool LooksLikeNotebook(byte[] bytes, string? fileName)
    {
        if (fileName?.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) == true)
            return true;
        foreach (var b in WithoutBom(bytes))
        {
            if (b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
                continue;
            return b == (byte)'{';
        }
        return false;
    }

    /// <summary>null — ноутбук корректен, иначе причина (для лога).</summary>
    public static string? Problem(byte[] bytes)
    {
        var span = WithoutBom(bytes);
        try
        {
            StrictUtf8.GetCharCount(span);
        }
        catch (DecoderFallbackException)
        {
            return "not utf-8";
        }

        try
        {
            using var doc = JsonDocument.Parse(span.ToArray(), new JsonDocumentOptions { MaxDepth = MaxDepth });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return "root is not an object";
            if (!root.TryGetProperty("nbformat", out var nbformat) || nbformat.ValueKind != JsonValueKind.Number
                || !nbformat.TryGetInt32(out var version) || version < 4)
                return "nbformat < 4";
            if (!root.TryGetProperty("cells", out var cells) || cells.ValueKind != JsonValueKind.Array)
                return "no cells";
            return null;
        }
        catch (JsonException e)
        {
            return e.Message;
        }
    }

    private static ReadOnlySpan<byte> WithoutBom(byte[] bytes)
    {
        ReadOnlySpan<byte> span = bytes;
        return span.StartsWith(Encoding.UTF8.Preamble) ? span[Encoding.UTF8.Preamble.Length..] : span;
    }
}
