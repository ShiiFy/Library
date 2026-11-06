using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.ComponentModel.DataAnnotations;
namespace Library.Recommendations.Api.Infrastructure
{
    public class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
    {
        public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception error, CancellationToken ct)
        {
            var status = error switch
            {
                ApiException e => e.Status,
                ValidationException => 400,
                DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } => 409,
                HttpRequestException => 503,
                OperationCanceledException when !context.RequestAborted.IsCancellationRequested => 503,
                _ => 500
            };
            logger.Log(status >= 500 ? LogLevel.Error : LogLevel.Warning, error, "Request failed {RequestId}", context.TraceIdentifier);
            var problem = new ProblemDetails { Status = status, Title = status == 409 ? "Конфликт записи или состояния." : status >= 500 ? "Ошибка сервиса или зависимости." : error.Message, Instance = context.Request.Path };
            problem.Extensions["requestId"] = context.TraceIdentifier;
            context.Response.StatusCode = status;
            await context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", cancellationToken: ct);
            return true;
        }
    }
}



