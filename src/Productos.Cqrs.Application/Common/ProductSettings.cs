namespace Productos.Cqrs.Application.Common;

/// <summary>
/// Configuracion parametrizable de reglas de productos (seccion ProductSettings de appsettings.json / ConfigMap).
/// </summary>
public sealed class ProductSettings
{
    public const string SectionName = "ProductSettings";

    public int MinimumStock { get; init; }
}
