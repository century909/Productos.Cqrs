using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Productos.Cqrs.Api.Middleware;
using Productos.Cqrs.Application.Common;
using Productos.Cqrs.Domain.Common;

namespace Productos.Cqrs.Api.ExceptionHandling;

/// <summary>
/// Traduce excepciones a ProblemDetails (RFC 9457):
/// ValidationException -> 400, NotFoundException -> 404, DomainException -> 422.
/// </summary>
public sealed class GlobalExceptionHandler(IProblemDetailsService problemDetails, ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        ProblemDetails problem = exception switch
        {
            ValidationException ve => new HttpValidationProblemDetails(
                ve.Errors.GroupBy(e => e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray()))
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Datos de entrada invalidos"
            },
            BadHttpRequestException bad => new ProblemDetails
            {
                Status = bad.StatusCode, Title = "Solicitud invalida", Detail = bad.Message
            },
            NombreProductoDuplicadoException => new HttpValidationProblemDetails(
                new Dictionary<string, string[]> { ["Nombre"] = [exception.Message] })
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Datos de entrada invalidos"
            },
            NotFoundException => new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound, Title = "Recurso no encontrado", Detail = exception.Message
            },
            DomainException => new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity, Title = "Regla de negocio violada", Detail = exception.Message
            },
            _ => new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError, Title = "Error interno"
            }
        };

        if (problem.Status >= StatusCodes.Status500InternalServerError)
        {
            // Unico lugar donde se registra el stack trace; el middleware agrega la linea resumen del request (Error).
            logger.LogError(exception, "{ErrorTitle}: {ExceptionType}", problem.Title, exception.GetType().Name);
        }
        else
        {
            // 4xx: no es un fallo del sistema. El middleware lo registra como Warning con este resumen (sin stack trace).
            context.Items[RequestLoggingMiddleware.ErrorItemKey] = $"| {problem.Title}: {Resumen(exception, problem)}";
            logger.LogWarning("Excepcion {ExceptionType} traducida a {StatusCode}", exception.GetType().Name, problem.Status);
        }

        context.Response.StatusCode = problem.Status!.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            Exception = exception,
            ProblemDetails = problem
        });
    }

    private static string Resumen(Exception exception, ProblemDetails problem) => exception switch
    {
        ValidationException ve => string.Join("; ", ve.Errors.Select(e => $"{e.PropertyName}: {e.ErrorMessage}")),
        _ => problem.Detail ?? exception.Message
    };
}
