using ClosedXML.Excel;
using Fiit.Api.Data;
using Fiit.Api.Domain;
using Fiit.Api.Services;
using Fiit.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Fiit.Api.Controllers;

/// <summary>П-8: сводная таблица «студенты своих курсов × опубликованные ДЗ своих курсов».</summary>
[ApiController]
[Route("api/gradebook")]
public class GradebookController(AppDbContext db, Access access, GradebookBuilder builder, TimeProvider time) : ControllerBase
{
    [HttpGet]
    public Task<GradebookDto> Get(int subjectId, int semesterYear, SemesterTerm semesterTerm, [FromQuery] int[]? courseIds, string? group, int? tagId,
        CancellationToken ct, int? homeworkId = null) =>
        builder.BuildAsync(access, subjectId, semesterYear, semesterTerm, courseIds, group, tagId, ct, homeworkId);

    /// <summary>П-8.7: экспорт текущего вида с учётом фильтров; homeworkId — только одно задание (выгрузка со страницы задания).</summary>
    [HttpGet("export.xlsx")]
    public async Task<FileContentResult> Export(int subjectId, int semesterYear, SemesterTerm semesterTerm, [FromQuery] int[]? courseIds, string? group, int? tagId,
        CancellationToken ct, int? homeworkId = null)
    {
        var book = await builder.BuildAsync(access, subjectId, semesterYear, semesterTerm, courseIds, group, tagId, ct, homeworkId);
        var subject = await db.Subjects.FindAsync([subjectId], ct);
        var sheet = GradebookSheet.From(book);

        using var workbook = new XLWorkbook();
        var ws = workbook.AddWorksheet("Оценки");
        for (var c = 0; c < sheet.Headers.Length; c++)
            ws.Cell(1, c + 1).Value = sheet.Headers[c];
        for (var r = 0; r < sheet.Rows.Length; r++)
        {
            for (var c = 0; c < sheet.Rows[r].Length; c++)
            {
                var cell = ws.Cell(r + 2, c + 1);
                switch (sheet.Rows[r][c])
                {
                    case decimal d: cell.Value = d; break;
                    case string s: cell.Value = s; break;
                }
            }
        }
        ws.Row(1).Style.Font.Bold = true;
        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents(1, Math.Min(sheet.Rows.Length + 1, 200));

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        var name = $"{subject?.Name ?? "Оценки"} {new SemesterDto(semesterYear, semesterTerm)}.xlsx";
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name);
    }

    // ── П-8.8: ссылка для Google Таблиц ──────────────────────────────

    /// <summary>Ссылка преподавателя на сводную предмета за семестр; null — ещё не создана или отключена.</summary>
    [HttpGet("feed")]
    public async Task<GradebookFeedDto> GetFeed(int subjectId, int semesterYear, SemesterTerm semesterTerm, CancellationToken ct)
    {
        await RequireCoursesAsync(subjectId, semesterYear, semesterTerm, ct);
        var feed = await FindFeedAsync(subjectId, semesterYear, semesterTerm, ct);
        return new GradebookFeedDto(feed?.Token, feed?.CreatedAt);
    }

    /// <summary>Создать ссылку или перевыпустить: старая сразу перестаёт работать.</summary>
    [HttpPost("feed")]
    public async Task<GradebookFeedDto> IssueFeed(int subjectId, int semesterYear, SemesterTerm semesterTerm, CancellationToken ct)
    {
        await RequireCoursesAsync(subjectId, semesterYear, semesterTerm, ct);
        var feed = await FindFeedAsync(subjectId, semesterYear, semesterTerm, ct);
        if (feed is null)
        {
            feed = new GradebookFeed { Token = "", TeacherId = access.Me, SubjectId = subjectId, SemesterYear = semesterYear, SemesterTerm = semesterTerm };
            db.GradebookFeeds.Add(feed);
        }
        feed.Token = Secrets.GenerateFeedToken();
        feed.CreatedAt = time.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return new GradebookFeedDto(feed.Token, feed.CreatedAt);
    }

    [HttpDelete("feed")]
    public async Task<IActionResult> DeleteFeed(int subjectId, int semesterYear, SemesterTerm semesterTerm, CancellationToken ct)
    {
        if (await FindFeedAsync(subjectId, semesterYear, semesterTerm, ct) is { } feed)
        {
            db.GradebookFeeds.Remove(feed);
            await db.SaveChangesAsync(ct);
        }
        return NoContent();
    }

    /// <summary>
    /// Сводная по ссылке без входа — её забирают Google Таблицы. Права владельца ссылки, без фильтров: все его курсы предмета.
    /// Ссылки нет, владелец отключён или курсов не осталось — 404, чтобы по ответу нельзя было отличить один случай от другого.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("~/api/feeds/gradebook/{token}.csv")]
    public async Task<IActionResult> FeedCsv(string token, CancellationToken ct)
    {
        var feed = await db.GradebookFeeds.Include(f => f.Teacher).FirstOrDefaultAsync(f => f.Token == token, ct);
        if (feed is null || feed.Teacher.DisabledAt is not null)
            return NotFound();
        var owner = access.As(feed.TeacherId);
        if (!await owner.MyCourses().AnyAsync(c => c.SubjectId == feed.SubjectId && c.SemesterYear == feed.SemesterYear && c.SemesterTerm == feed.SemesterTerm, ct))
            return NotFound();

        var book = await builder.BuildAsync(owner, feed.SubjectId, feed.SemesterYear, feed.SemesterTerm, null, null, null, ct);
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Robots-Tag"] = "noindex";
        return File(System.Text.Encoding.UTF8.GetBytes(GradebookSheet.From(book).ToCsv()), "text/csv; charset=utf-8");
    }

    private Task<GradebookFeed?> FindFeedAsync(int subjectId, int year, SemesterTerm term, CancellationToken ct) =>
        db.GradebookFeeds.FirstOrDefaultAsync(f => f.TeacherId == access.Me && f.SubjectId == subjectId && f.SemesterYear == year && f.SemesterTerm == term, ct);

    private async Task RequireCoursesAsync(int subjectId, int year, SemesterTerm term, CancellationToken ct)
    {
        if (!await access.MyCourses().AnyAsync(c => c.SubjectId == subjectId && c.SemesterYear == year && c.SemesterTerm == term, ct))
            throw ApiException.NotFound("Курс не найден");
    }
}
