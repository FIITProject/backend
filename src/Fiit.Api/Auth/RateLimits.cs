using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Fiit.Api.Auth;

/// <summary>
/// Ограничение частоты для публичных эндпоинтов. API стоит за nginx и Traefik, адрес клиента до него не доходит,
/// поэтому лимит общий на всех: регистрации редки, и он защищает только от массового заведения аккаунтов (П-1.6).
/// </summary>
public static class RateLimits
{
    public const string Register = "register";
    public const string Section = "RateLimits";

    public static IServiceCollection AddFiitRateLimits(this IServiceCollection services, IConfiguration config)
    {
        var perWindow = config.GetValue($"{Section}:RegistrationsPerTenMinutes", 20);
        return services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddFixedWindowLimiter(Register, w =>
            {
                w.PermitLimit = perWindow;
                w.Window = TimeSpan.FromMinutes(10);
                w.QueueLimit = 0;
            });
            o.OnRejected = (ctx, ct) => new ValueTask(ctx.HttpContext.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Слишком много регистраций, попробуйте через несколько минут",
            }, ct));
        });
    }
}
