namespace Fiit.Api.Domain;

public class Teacher
{
    public int Id { get; set; }
    public required string Login { get; set; }
    public required string PasswordHash { get; set; }
    public required string FullName { get; set; }
    /// <summary>Вошёл с временным паролем — до смены пароля доступны только /api/auth и /api/me.</summary>
    public bool MustChangePassword { get; set; }
    /// <summary>Кто завёл аккаунт; null — зарегистрировался сам (П-1.5) или заведён из командной строки.</summary>
    public int? AddedById { get; set; }
    public Teacher? AddedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DisabledAt { get; set; }
    /// <summary>Логин при самостоятельной регистрации (П-1.6): 3–100 символов — латиница, цифры и «.-_@+», так что подойдёт и почта.</summary>
    public static bool IsValidLogin(string login) =>
        login.Length is >= 3 and <= 100 && login.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or '@' or '+');

    /// <summary>Токены, выпущенные раньше этого момента, недействительны (отключение, смена/сброс пароля).</summary>
    public DateTimeOffset SessionsValidFrom { get; set; }
}
