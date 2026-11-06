using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Library.Payments.Api.Infrastructure;

// Единый формат ошибок, технические детали остаются в журнале.
public class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception,
        CancellationToken cancellationToken)
    {
        var status = exception switch
        {
            ApiException expected => expected.StatusCode,
            ValidationException => 400,
            HttpRequestException or TimeoutException => 503,
            OperationCanceledException when !context.RequestAborted.IsCancellationRequested => 503,
            _ => 500
        };
        logger.Log(status >= 500 ? LogLevel.Error : LogLevel.Warning, exception,
            "Ошибка запроса {RequestId}, статус {Status}", context.TraceIdentifier, status);
        context.Response.StatusCode = status;
        var problem = new ProblemDetails
        {
            Status = status,
            Title = status >= 500 ? "Сервис временно не может выполнить запрос." : exception.Message,
            Instance = context.Request.Path.Value
        };
        problem.Extensions["requestId"] = context.TraceIdentifier;
        await context.Response.WriteAsJsonAsync(problem, options: null,
            contentType: "application/problem+json", cancellationToken: cancellationToken);
        return true;
    }
}
