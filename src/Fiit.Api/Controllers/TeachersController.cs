using Fiit.Api.Data;
using Fiit.Api.Domain;
using Fiit.Api.Services;
using Fiit.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Fiit.Api.Controllers;

/// <summary>
/// П-10: преподаватели. Завести аккаунт коллеге может любой; сбросить пароль и отключить — только тот, кто завёл.
/// С открытой регистрацией (П-1.6) список — не все аккаунты сервиса, а «знакомые»: коллеги по моим курсам,
/// заведённые мной и тот, кто завёл меня. Остальных находят по точному логину (<see cref="Lookup"/>).
/// </summary>
[ApiController]
[Route("api/teachers")]
public class TeachersController(AppDbContext db, Access access, TimeProvider time) : ControllerBase
{
    [HttpGet]
    public async Task<TeacherDto[]> List(CancellationToken ct)
    {
        var me = access.Me;
        var myCourses = access.MyCourses();
        var colleagues = myCourses.Select(c => c.AdminTeacherId)
            .Concat(myCourses.SelectMany(c => c.Accesses).Select(a => a.TeacherId));
        var addedMe = db.Teachers.Where(t => t.Id == me).Select(t => t.AddedById);
        return await Project(db.Teachers
                .Where(t => t.Id == me || t.AddedById == me || colleagues.Contains(t.Id) || addedMe.Contains(t.Id))
                .OrderBy(t => t.FullName), me)
            .ToArrayAsync(ct);
    }

    /// <summary>Найти коллегу по точному логину (без учёта регистра), чтобы добавить в курс (П-3).</summary>
    [HttpGet("lookup")]
    public async Task<TeacherDto> Lookup(string login, CancellationToken ct)
    {
        var value = login.Trim().TrimStart('@').ToLower();
        return await Project(db.Teachers.Where(t => t.Login.ToLower() == value), access.Me).FirstOrDefaultAsync(ct)
            ?? throw ApiException.NotFound("Преподавателя с таким логином нет");
    }

    private static IQueryable<TeacherDto> Project(IQueryable<Teacher> teachers, int me) =>
        teachers.Select(t => new TeacherDto(t.Id, t.FullName, t.Login, t.AddedById, t.AddedBy!.FullName, t.CreatedAt, t.DisabledAt != null, t.AddedById == me));

    [HttpPost]
    public async Task<TempPasswordResponse> Create(CreateTeacherRequest request, CancellationToken ct)
    {
        var login = request.Login.Trim();
        var fullName = string.Join(' ', request.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (login.Length is 0 or > 100 || fullName.Length is 0 or > 200)
            throw ApiException.BadRequest("Укажите ФИО и логин");
        if (await db.Teachers.AnyAsync(t => t.Login.ToLower() == login.ToLower(), ct))
            throw ApiException.Conflict($"Логин «{login}» уже занят");

        var password = Secrets.GenerateTemporary();
        var now = time.GetUtcNow();
        var teacher = new Teacher
        {
            Login = login,
            FullName = fullName,
            PasswordHash = Secrets.Hash(password),
            MustChangePassword = true,
            AddedById = access.Me,
            CreatedAt = now,
            SessionsValidFrom = now,
        };
        db.Teachers.Add(teacher);
        await db.SaveChangesAsync(ct);
        return new TempPasswordResponse(teacher.Id, login, password);
    }

    /// <summary>П-10.3: новый временный пароль коллеге, которого завёл я; его текущие сессии завершаются.</summary>
    [HttpPost("{id:int}/reset-password")]
    public async Task<TempPasswordResponse> ResetPassword(int id, CancellationToken ct)
    {
        if (id == access.Me)
            throw ApiException.BadRequest("Свой пароль меняется в профиле");
        var teacher = await db.Teachers.FindAsync([id], ct) ?? throw ApiException.NotFound("Преподаватель не найден");
        if (teacher.AddedById != access.Me)
            throw ApiException.Forbidden("Сбросить пароль может только тот, кто завёл аккаунт");

        var password = Secrets.GenerateTemporary();
        teacher.PasswordHash = Secrets.Hash(password);
        teacher.MustChangePassword = true;
        teacher.SessionsValidFrom = time.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return new TempPasswordResponse(teacher.Id, teacher.Login, password);
    }

    [HttpPost("{id:int}/disable")]
    public Task Disable(int id, CancellationToken ct) => SetDisabled(id, true, ct);

    [HttpPost("{id:int}/enable")]
    public Task Enable(int id, CancellationToken ct) => SetDisabled(id, false, ct);

    /// <summary>П-10.4: только тот, кто добавил. Отключённый не может войти, его курсы, ДЗ и проверки сохраняются.</summary>
    private async Task SetDisabled(int id, bool disabled, CancellationToken ct)
    {
        var teacher = await db.Teachers.FindAsync([id], ct) ?? throw ApiException.NotFound("Преподаватель не найден");
        if (teacher.AddedById != access.Me)
            throw ApiException.Forbidden("Отключить преподавателя может только тот, кто его добавил");

        var now = time.GetUtcNow();
        teacher.DisabledAt = disabled ? teacher.DisabledAt ?? now : null;
        if (disabled)
            teacher.SessionsValidFrom = now;
        await db.SaveChangesAsync(ct);
    }
}
