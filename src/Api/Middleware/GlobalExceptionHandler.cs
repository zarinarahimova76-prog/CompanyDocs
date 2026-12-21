using CompanyDocs.Application.Common;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CompanyDocs.Api.Middleware;

/// <summary>Единая обработка ошибок: ответы в формате ProblemDetails без технических подробностей.</summary>
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, title, detail) = exception switch
        {
            NotFoundException e => (404, "Не найдено", e.Message),
            ForbiddenException e => (403, "Доступ запрещён", e.Message),
            ConflictException e => (409, "Конфликт", e.Message),
            BadRequestException e => (400, "Некорректный запрос", e.Message),
            UnauthorizedException e => (401, "Требуется аутентификация", e.Message),
            ValidationException => (400, "Ошибка валидации", "Проверьте переданные данные."),
            DbUpdateConcurrencyException => (409, "Конфликт изменений", "Данные были изменены другим пользователем. Повторите запрос."),
            DbUpdateException => (409, "Конфликт данных", "Операцию не удалось выполнить из-за конфликта данных."),
            BadHttpRequestException e => (e.StatusCode, "Некорректный запрос", e.StatusCode == 413 ? "Запрос слишком большой." : "Некорректный запрос."),
            OperationCanceledException => (499, "Запрос отменён", "Запрос отменён клиентом."),
            _ => (500, "Внутренняя ошибка сервера", "Произошла внутренняя ошибка. Сообщите идентификатор запроса администратору."),
        };

        if (status >= 500) logger.LogError(exception, "Необработанная ошибка при {Method} {Path}", context.Request.Method, context.Request.Path);
        else if (status != 499) logger.LogInformation("Запрос отклонён ({Status}): {Reason}", status, exception.GetType().Name);

        context.Response.StatusCode = status;
        ProblemDetails body;
        if (exception is ValidationException ve)
        {
            body = new ValidationProblemDetails(ve.Errors.GroupBy(x => x.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(x => x.ErrorMessage).Distinct().ToArray()));
        }
        else body = new ProblemDetails();
        body.Status = status;
        body.Title = title;
        body.Detail = detail;
        if (context.Items[CorrelationIdMiddleware.ItemKey] is string cid) body.Extensions["correlationId"] = cid;

        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = body, Exception = exception });
    }
}
