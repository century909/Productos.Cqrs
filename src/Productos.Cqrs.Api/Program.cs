using Productos.Cqrs.Api.Endpoints;
using Productos.Cqrs.Api.ExceptionHandling;
using Productos.Cqrs.Application;
using Productos.Cqrs.Application.Common;
using Productos.Cqrs.Infrastructure;
using Scalar.AspNetCore;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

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

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapProductosEndpoints();
app.MapHealthChecks("/health");

app.Run();
