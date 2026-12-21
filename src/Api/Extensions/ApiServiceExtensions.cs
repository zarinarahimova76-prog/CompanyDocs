using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using CompanyDocs.Api.Middleware;
using CompanyDocs.Api.Services;
using CompanyDocs.Application.Abstractions;
using CompanyDocs.Infrastructure.Identity;
using CompanyDocs.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

namespace CompanyDocs.Api.Extensions;

public static class ApiServiceExtensions
{
    /// <summary>Максимальный размер запроса на загрузку (файл до 25 МБ + служебные поля формы).</summary>
    public const long UploadRequestLimit = 27L * 1024 * 1024;

    public static IServiceCollection AddApi(this IServiceCollection services, IConfiguration config)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();

        services.AddControllers(o => o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true)
            .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = UploadRequestLimit);

        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();

        // ---- JWT
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((o, jwt) =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new()
                {
                    ValidIssuer = jwt.Value.Issuer,
                    ValidAudience = jwt.Value.Audience,
                    IssuerSigningKey = jwt.Value.CreateKey(),
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "sub",
                    RoleClaimType = "role",
                };
                o.Events = new JwtBearerEvents { OnTokenValidated = ValidateUserStillValidAsync };
            });
        // По умолчанию все эндпойнты требуют вход; открытые помечены [AllowAnonymous].
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        // ---- ограничение частоты запросов для входа
        var permit = config.GetValue("RateLimiting:AuthPermitPerMinute", 20);
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permit, Window = TimeSpan.FromMinutes(1) }));
        });

        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);

        // ---- Swagger
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(o =>
        {
            o.SwaggerDoc("v1", new OpenApiInfo { Title = "CompanyDocs API", Version = "v1", Description = "Внутренний документооборот компании" });
            o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
                Description = "Вставьте access-токен из /api/auth/login (без слова Bearer).",
            });
            o.AddSecurityRequirement(doc => new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", doc)] = [] });
        });
        return services;
    }

    /// <summary>
    /// Токен действует, только пока пользователь существует, не заблокирован и его SecurityStamp не изменился
    /// (смена роли или блокировка немедленно отзывают выданные access-токены).
    /// </summary>
    static async Task ValidateUserStillValidAsync(TokenValidatedContext ctx)
    {
        var principal = ctx.Principal;
        var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        if (!int.TryParse(principal?.FindFirst("sub")?.Value, out var id)) { ctx.Fail("Некорректный токен."); return; }
        var user = await db.Users.AsNoTracking().Where(u => u.Id == id)
            .Select(u => new { u.SecurityStamp, u.IsBlocked }).FirstOrDefaultAsync(ctx.HttpContext.RequestAborted);
        if (user is null || user.IsBlocked || user.SecurityStamp != principal!.FindFirst(JwtClaims.SecurityStamp)?.Value)
            ctx.Fail("Токен больше не действителен.");
    }
}
