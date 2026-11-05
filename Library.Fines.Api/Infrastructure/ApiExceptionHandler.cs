using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace Library.Fines.Api.Infrastructure
{
    public class ApiExceptionHandler : IExceptionHandler
    {
        private readonly ILogger<ApiExceptionHandler> _logger;

        public ApiExceptionHandler(ILogger<ApiExceptionHandler> logger)
        {
            _logger = logger;
        }

        public async ValueTask<bool> TryHandleAsync(
            HttpContext httpContext,
            Exception exception,
            CancellationToken cancellationToken)
        {
            var isValidationError = exception is ValidationException;

            var isDependencyError = exception is HttpRequestException ||
                                    exception is TimeoutException ||
                                    (exception is OperationCanceledException &&
                                    !httpContext.RequestAborted.IsCancellationRequested);

            var status = isValidationError ? StatusCodes.Status400BadRequest : isDependencyError
                            ? StatusCodes.Status503ServiceUnavailable
                            : StatusCodes.Status500InternalServerError;

            if (isValidationError)
            {
                _logger.LogWarning(
                    "Ошибка проверки данных. RequestId: {RequestId}",
                    httpContext.TraceIdentifier);
            }
            else
            {
                _logger.LogError(
                    exception,
                    "Ошибка обработки запроса. RequestId: {RequestId}",
                    httpContext.TraceIdentifier);
            }

            var problem = new ProblemDetails
            {
                Status = status,
                Title = isValidationError ? "Некорректные данные." : isDependencyError
                            ? "Зависимый сервис временно недоступен."
                            : "Внутренняя ошибка сервиса.",
                Detail = isValidationError ? exception.Message : null,
                Instance = httpContext.Request.Path.Value
            };

            problem.Extensions["requestId"] = httpContext.TraceIdentifier;

            httpContext.Response.StatusCode = status;

            await httpContext.Response.WriteAsJsonAsync(
                problem,
                options: null,
                contentType: "application/problem+json",
                cancellationToken: cancellationToken);

            return true;
        }
    }
}
