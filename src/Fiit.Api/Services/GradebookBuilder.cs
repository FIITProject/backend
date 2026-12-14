using Fiit.Api.Data;
using Fiit.Api.Domain;
using Fiit.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Fiit.Api.Services;

/// <summary>П-8: сводная «студенты курсов × опубликованные ДЗ» с правами переданного <see cref="Access"/>.</summary>
public class GradebookBuilder(AppDbContext db, StudentFactsLoader factsLoader, HomeworkStats stats, TimeProvider time)
{
    public async Task<GradebookDto> BuildAsync(Access access, int subjectId, int year, SemesterTerm term, int[]? courseIds, string? group, int? tagId, CancellationToken ct,
        int? homeworkId = null)
    {
        var coursesQuery = access.MyCourses().Where(c => c.SubjectId == subjectId && c.SemesterYear == year && c.SemesterTerm == term);
        if (courseIds is { Length: > 0 })
            coursesQuery = coursesQuery.Where(c => courseIds.Contains(c.Id));
        if (!string.IsNullOrWhiteSpace(group))
        {
            var g = GroupName.Parse(group, null)?.Group ?? group.Trim().ToUpperInvariant();
            coursesQuery = coursesQuery.Where(c => c.Subgroup.Group.Name == g);
        }
        var courses = await coursesQuery.Include(c => c.Subgroup).ThenInclude(s => s.Group).ToListAsync(ct);
        var rowCourseIds = courses.Select(c => c.Id).ToList();

        var enrollmentsQuery = db.Enrollments.Where(e => rowCourseIds.Contains(e.CourseId) && e.Status == EnrollmentStatus.Approved);
        if (tagId is not null)
            enrollmentsQuery = enrollmentsQuery.Where(e => db.StudentTags.Any(t => t.TagId == tagId && t.StudentId == e.StudentId));
        var students = (await enrollmentsQuery.Include(e => e.Student).ToListAsync(ct))
            .GroupBy(e => e.StudentId).Select(g => g.First())
            .OrderBy(e => e.Student.LastName).ThenBy(e => e.Student.FirstName)
            .ToList();

        var homeworks = await access.MyHomeworks()
            .Where(h => h.SubjectId == subjectId && h.SemesterYear == year && h.SemesterTerm == term && h.PublishedAt != null)
            .Where(h => homeworkId == null || h.Id == homeworkId)
            .Include(h => h.Courses).Include(h => h.Targets)
            .OrderBy(h => h.Deadline).ThenBy(h => h.Id)
            .AsSplitQuery()
            .ToListAsync(ct);
        var hwIds = homeworks.Select(h => h.Id).ToList();
        var counts = await stats.CountsAsync(homeworks, ct);
        var latest = await stats.LatestWithCountAsync(hwIds, ct);
        var facts = await factsLoader.ForCoursesAsync(homeworks.SelectMany(h => h.Courses).Select(c => c.Id).Union(rowCourseIds).Distinct().ToList(), ct);
        var now = time.GetUtcNow();
        var courseById = courses.ToDictionary(c => c.Id);

        var rows = students.Select(e =>
        {
            var f = facts.GetValueOrDefault(e.StudentId) ?? new StudentFacts(e.StudentId, new HashSet<int>(), new HashSet<int>());
            var cells = homeworks.Select(h =>
            {
                var assigned = Recipients.Matches(h.Courses.Select(c => c.Id).ToList(), h.Targets, f);
                var hasSub = latest.TryGetValue((h.Id, e.StudentId), out var info);
                var status = Grading.Cell(assigned, hasSub ? info.Latest : null, h.Deadline, now);
                var sentScore = hasSub && info.Latest.Review is { IsSent: true } r ? r.SentTotal : null;
                var late = hasSub && Grading.IsLate(info.Latest.SubmittedAt, h.Deadline);
                var reviewedBy = hasSub && info.Latest.Review?.SentBy is { } by ? Notifier.ShortName(by.FullName) : null;
                return new GradebookCell(h.Id, status, sentScore, late, hasSub ? info.Versions : 0, hasSub ? info.Latest.Id : null, reviewedBy,
                    hasSub ? info.Latest.SubmittedAt : null);
            }).ToArray();
            var total = Grading.Total(cells.Where(c => c.Status is CellStatus.Reviewed or CellStatus.ReviewedWithUnsentChanges).Select(c => c.Score));
            var course = courseById[e.CourseId];
            return new GradebookRow(e.StudentId, e.Student.LastName, e.Student.FirstName, course.Subgroup.Group.Name,
                Notifier.CourseName(course), course.Id, cells, total);
        }).ToArray();

        var columns = homeworks.Select(h => new GradebookHomework(h.Id, h.Title, h.Deadline, h.Link,
            counts[h.Id].Recipients, counts[h.Id].Submitted, counts[h.Id].Reviewed)).ToArray();
        return new GradebookDto(columns, rows);
    }
}

/// <summary>Сводная в виде таблицы для выгрузок (Excel, CSV): заголовки и строки; в ячейке — балл (decimal), текст или пусто.</summary>
public record GradebookSheet(string[] Headers, object?[][] Rows)
{
    public static GradebookSheet From(GradebookDto book)
    {
        var headers = new List<string> { "Фамилия", "Имя", "Группа", "Подгруппа" };
        foreach (var hw in book.Homeworks)
            headers.AddRange([hw.Title, "Опоздание"]);
        headers.Add("Итог");

        var rows = book.Rows.Select(r =>
        {
            var values = new List<object?> { r.LastName, r.FirstName, r.GroupName, r.SubgroupName };
            foreach (var cell in r.Cells)
            {
                values.Add(cell.Score is { } score && cell.Status is CellStatus.Reviewed or CellStatus.ReviewedWithUnsentChanges ? score : StatusText(cell.Status));
                values.Add(cell.IsLate ? "да" : null);
            }
            values.Add(r.Total);
            return values.ToArray();
        }).ToArray();
        return new GradebookSheet(headers.ToArray(), rows);
    }

    public static string StatusText(CellStatus status) => status switch
    {
        CellStatus.NotAssigned => "не назначено",
        CellStatus.NotSubmitted => "не сдано",
        CellStatus.Overdue => "не сдано, просрочено",
        CellStatus.OnReview => "на проверке",
        CellStatus.Reviewed => "проверено",
        CellStatus.ReviewedWithUnsentChanges => "проверено, есть неотправленные правки",
        _ => "",
    };

    /// <summary>
    /// CSV (RFC 4180, UTF-8, запятая, числа с точкой). Google Таблицы в русской локали читают точку как разделитель дробной части,
    /// только если в IMPORTDATA указать локаль: <c>=IMPORTDATA("…"; ","; "en_US")</c>.
    /// </summary>
    public string ToCsv()
    {
        var sb = new System.Text.StringBuilder();
        void Line(IEnumerable<object?> values) =>
            sb.Append(string.Join(',', values.Select(v => Field(v switch
            {
                null => "",
                decimal d => d.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture),
                _ => v.ToString() ?? "",
            })))).Append("\r\n");
        Line(Headers);
        foreach (var row in Rows)
            Line(row);
        return sb.ToString();
    }

    // Кавычки — если в значении запятая, кавычка или перевод строки. Формул в значениях не бывает:
    // ФИО студента — только буквы, пробел и дефис (С-1.5), остальное вводит сам преподаватель
    private static string Field(string value) =>
        value.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
}
