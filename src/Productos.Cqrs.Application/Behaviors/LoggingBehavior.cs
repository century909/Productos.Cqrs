using System.Diagnostics;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Productos.Cqrs.Application.Abstractions.Messaging;
using Productos.Cqrs.Application.Common;
using Productos.Cqrs.Domain.Common;

namespace Productos.Cqrs.Application.Behaviors;

/// <summary>
/// Traza cada command/query en nivel DEBUG (detalle para desarrollo). El resumen por request (Information/Warning/Error)
/// lo emite el middleware HTTP y el stack trace de errores 5xx el GlobalExceptionHandler: asi cada evento se
/// registra una sola vez y en el nivel correcto.
/// </summary>
internal sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var nombre = typeof(TRequest).Name;
        var inicio = Stopwatch.GetTimestamp();
        logger.LogDebug("Ejecutando {Request}", nombre);
        try
        {
            var response = await next();
            logger.LogDebug("{Request} completado en {ElapsedMs:N1} ms", nombre, Stopwatch.GetElapsedTime(inicio).TotalMilliseconds);
            return response;
        }
        catch (Exception ex) when (ex is ValidationException or DomainException or NotFoundException)
        {
            // Rechazo esperado (4xx): no es un fallo del sistema.
            logger.LogDebug("{Request} rechazado en {ElapsedMs:N1} ms: {Reason}", nombre, Stopwatch.GetElapsedTime(inicio).TotalMilliseconds, ex.Message);
            throw;
        }
        catch (Exception)
        {
            logger.LogDebug("{Request} fallo en {ElapsedMs:N1} ms (el detalle se registra en el manejador global)", nombre, Stopwatch.GetElapsedTime(inicio).TotalMilliseconds);
            throw;
        }
    }
}
