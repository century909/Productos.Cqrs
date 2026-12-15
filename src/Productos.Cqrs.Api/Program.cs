using Productos.Cqrs.Api.Endpoints;
using Productos.Cqrs.Api.ExceptionHandling;
using Productos.Cqrs.Api.Logging;
using Productos.Cqrs.Api.Middleware;
using Productos.Cqrs.Application;
using Productos.Cqrs.Application.Common;
using Productos.Cqrs.Infrastructure;
using Scalar.AspNetCore;
using Serilog;
using System.Text.Json.Serialization;

// Logger de arranque: captura (Fatal) los errores que ocurren antes de que el host exista.
Log.Logger = SerilogConfiguration.CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Serilog reemplaza al logging por defecto. Sinks asincronos: consola + Seq.
    builder.Host.UseSerilog((context, _, logger) =>
        SerilogConfiguration.Configure(logger, context.Configuration, context.HostingEnvironment));

    builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
    builder.Services.AddOpenApi();
    builder.Services.AddProblemDetails();
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
    builder.Services.AddHealthChecks();

    // Composition Root
    var productSettings = builder.Configuration
        .GetSection(ProductSettings.SectionName)
        .Get<ProductSettings>() ?? new ProductSettings();

    builder.Services.AddApplication(productSettings);

    var connectionString = builder.Configuration.GetConnectionString("BootcampDb")
        ?? throw new InvalidOperationException(
            "Falta la cadena de conexion 'ConnectionStrings:BootcampDb' en appsettings.json.");

    builder.Services.AddInfrastructure(connectionString);

    var app = builder.Build();

    // Orden importante: el logging envuelve al manejador de excepciones para ver el status final.
    app.UseMiddleware<RequestLoggingMiddleware>();
    app.UseExceptionHandler();

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
        app.MapScalarApiReference();
    }

    app.MapProductosEndpoints();
    app.MapHealthChecks("/health");

    Log.Information("Iniciando {Application} en entorno {Environment}",
        SerilogConfiguration.ApplicationName, app.Environment.EnvironmentName);
    app.Run();
    return 0;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "La aplicacion termino inesperadamente durante el arranque");
    return 1;
}
finally
{
    // Vacia los buffers de los sinks asincronos (Seq) antes de salir.
    Log.CloseAndFlush();
}
