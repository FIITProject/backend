using Fiit.Contracts;

namespace Fiit.Api.Services;

/// <summary>
/// Пускает в хранилище только безопасный файл (С-5.2): PDF — разбор и поиск активного содержимого, ноутбук — разбор JSON; затем антивирус.
/// Текст ошибки бот показывает студенту как есть.
/// </summary>
public class SubmissionFileGuard(IMalwareScanner scanner, ILogger<SubmissionFileGuard> log)
{
    public async Task EnsureSafeAsync(byte[] pdf, string context, CancellationToken ct)
    {
        var check = PdfSafety.Check(pdf);
        switch (check.Verdict)
        {
            case PdfVerdict.Invalid:
                throw ApiException.BadRequest("Нужен файл в формате PDF — этот файл не открывается как PDF", ErrorCodes.NotPdf);
            case PdfVerdict.Encrypted:
                throw ApiException.BadRequest("PDF защищён паролем. Сохраните его без защиты и пришлите снова", ErrorCodes.PdfEncrypted);
            case PdfVerdict.TooManyPages:
                throw ApiException.BadRequest($"Слишком много страниц, максимум {PdfSafety.MaxPages}", ErrorCodes.PdfTooManyPages);
            case PdfVerdict.ActiveContent:
                log.LogWarning("Rejected PDF with active content {Marker} ({Context})", check.Detail, context);
                throw ApiException.BadRequest(
                    "В файле есть активное содержимое (скрипты, вложенные файлы или запуск программ), такой файл сдать нельзя. " +
                    "Сохраните работу заново через «Печать → Сохранить как PDF» и пришлите снова",
                    ErrorCodes.PdfUnsafe);
        }
        await ScanAsync(pdf, context, ct);
    }

    public async Task EnsureSafeNotebookAsync(byte[] notebook, string context, CancellationToken ct)
    {
        if (NotebookSafety.Problem(notebook) is { } problem)
        {
            log.LogInformation("Rejected notebook: {Problem} ({Context})", problem, context);
            throw ApiException.BadRequest(
                "Файл не открывается как ноутбук Jupyter. Скачайте его заново (в Colab: «Файл → Скачать → Скачать .ipynb») и пришлите снова",
                ErrorCodes.InvalidNotebook);
        }
        await ScanAsync(notebook, context, ct);
    }

    private async Task ScanAsync(byte[] file, string context, CancellationToken ct)
    {
        ScanResult scan;
        try
        {
            scan = await scanner.ScanAsync(file, ct);
        }
        catch (MalwareScanUnavailableException e)
        {
            log.LogError(e, "Malware scan unavailable ({Context})", context);
            throw new ApiException(StatusCodes.Status503ServiceUnavailable, "Не удалось проверить файл, попробуйте прислать его позже", ErrorCodes.ScanUnavailable);
        }
        if (!scan.Clean)
        {
            log.LogWarning("Rejected infected file: {Threat} ({Context})", scan.Threat, context);
            throw ApiException.BadRequest("Файл не прошёл антивирусную проверку, такой файл сдать нельзя", ErrorCodes.PdfInfected);
        }
    }
}
