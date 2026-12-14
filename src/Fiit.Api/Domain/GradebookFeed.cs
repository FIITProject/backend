using Fiit.Contracts;

namespace Fiit.Api.Domain;

/// <summary>
/// П-8.8: секретная ссылка на сводную в CSV — для <c>=IMPORTDATA(…)</c> в Google Таблицах.
/// Одна на преподавателя, предмет и семестр. Таблица строится с правами владельца ссылки, как если бы он открыл сводную сам;
/// владельца отключили или у него не осталось курсов — ссылка не работает.
/// </summary>
public class GradebookFeed
{
    public int Id { get; set; }
    public required string Token { get; set; }
    public int TeacherId { get; set; }
    public Teacher Teacher { get; set; } = null!;
    public int SubjectId { get; set; }
    public int SemesterYear { get; set; }
    public SemesterTerm SemesterTerm { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
