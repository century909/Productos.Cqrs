using System.Reflection;
using Serilog;
using Serilog.Events;

namespace Productos.Cqrs.Api.Logging;

/// <summary>
/// Configuracion central de Serilog. Niveles minimos y overrides: seccion "Serilog" (appsettings / env vars
/// Serilog__MinimumLevel__Default). Destinos: consola (stdout, visible con kubectl logs) y Seq, ambos ASINCRONOS
/// (Serilog.Sinks.Async) para que escribir logs nunca bloquee el request.
/// </summary>
public static class SerilogConfiguration
{
    public const string ApplicationName = "Productos.Cqrs.Api";

    private const string ConsoleTemplate =
        "[{Timestamp:HH:mm:ss.fff} {Level:u3}] {SourceContext} {Message:lj} " +
        "{{CorrelationId={CorrelationId}}}{NewLine}{Exception}";

    /// <summary>Logger minimo para capturar fallos de arranque (antes de construir el host).</summary>
    public static Serilog.ILogger CreateBootstrapLogger() => new LoggerConfiguration()
        .MinimumLevel.Information()
        .Enrich.WithProperty("Application", ApplicationName)
        .WriteTo.Console()
        .CreateBootstrapLogger();

    public static void Configure(
        LoggerConfiguration logger, IConfiguration configuration, IHostEnvironment environment)
    {
        var version = Assembly.GetEntryAssembly()?
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0] ?? "unknown";

        logger
            .ReadFrom.Configuration(configuration)           // MinimumLevel + Overrides
            .Enrich.FromLogContext()                         // CorrelationId, RequestHost, ClientIp, UserAgent...
            .Enrich.WithMachineName()                        // En Kubernetes = nombre del pod
            .Enrich.WithThreadId()
            .Enrich.WithProcessId()
            .Enrich.WithProperty("Application", ApplicationName)
            .Enrich.WithProperty("Environment", environment.EnvironmentName)
            .Enrich.WithProperty("Version", version);

        // Metadatos del pod (inyectados por la downward API del Deployment). Solo si existen.
        AddFromEnv(logger, "PodName", "POD_NAME");
        AddFromEnv(logger, "PodNamespace", "POD_NAMESPACE");
        AddFromEnv(logger, "PodIp", "POD_IP");
        AddFromEnv(logger, "NodeName", "NODE_NAME");

        logger.WriteTo.Async(a => a.Console(outputTemplate: ConsoleTemplate));

        var seqUrl = configuration["Seq:ServerUrl"];
        if (!string.IsNullOrWhiteSpace(seqUrl))
        {
            var apiKey = configuration["Seq:ApiKey"];
            logger.WriteTo.Async(a => a.Seq(
                seqUrl,
                apiKey: string.IsNullOrWhiteSpace(apiKey) ? null : apiKey,
                restrictedToMinimumLevel: LogEventLevel.Verbose));
        }
    }

    private static void AddFromEnv(LoggerConfiguration logger, string property, string variable)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        if (!string.IsNullOrWhiteSpace(value))
            logger.Enrich.WithProperty(property, value);
    }
}
