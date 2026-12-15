# Productos CQRS (.NET 10 + PostgreSQL)

API REST de gestión de productos construida con **.NET 10 (Minimal API)** aplicando **Clean Architecture** y **CQRS** (*Command Query Responsibility Segregation*) con un **mediator propio y liviano** (sin MediatR), validaciones transversales con **FluentValidation**, persistencia con **Entity Framework Core + PostgreSQL** y respuestas de error estandarizadas bajo **ProblemDetails (RFC 9457)**. El **stock mínimo** es parametrizable por `appsettings.json`, variables de entorno o `ConfigMap`. Los logs son **estructurados** (Serilog) y se centralizan en **Seq**.

---

## Arquitectura y flujo CQRS

La solución separa explícitamente las operaciones que modifican el estado (**Commands**) de las consultas de lectura (**Queries**):

- **Lado de escritura (Commands):** pasa por el pipeline del mediator (`LoggingBehavior` → `ValidationBehavior`), carga o crea el agregado raíz `Producto` mediante `IProductoRepository`, ejecuta invariantes de dominio y persiste los cambios con `IUnitOfWork`.
- **Lado de lectura (Queries):** pasa por el mismo pipeline (`LoggingBehavior` → `ValidationBehavior`), pero consulta directamente `IProductosReadStore` con `AsNoTracking()` y proyección directa a `ProductoResponse`, sin instanciar agregados ni rastrear entidades.

```mermaid
flowchart LR
    HTTP["Minimal API<br/>(ProductosEndpoints)"] -->|ISender.Send| LB["LoggingBehavior"]
    LB --> VB["ValidationBehavior<br/>(FluentValidation)"]

    VB -->|ICommand| CH["Command Handlers"]
    CH --> DOM["Agregado Producto<br/>(Invariantes de dominio)"]
    CH --> REPO["IProductoRepository + IUnitOfWork<br/>(EF Core Tracking)"]
    REPO --> DB[("PostgreSQL<br/>public.products")]

    VB -->|IQuery| QH["Query Handlers"]
    QH --> RS["IProductosReadStore<br/>(AsNoTracking + DTO)"]
    RS --> DB
```

### Capas de la solución

| Proyecto | Responsabilidad | Dependencias |
| :--- | :--- | :--- |
| `Productos.Cqrs.Domain` | Agregado raíz `Producto`, entidad base `Entity`, `DomainException` e interfaces del lado de escritura (`IProductoRepository`, `IUnitOfWork`). C# puro, sin dependencias externas. | Ninguna |
| `Productos.Cqrs.Application` | Contratos e implementación del mediator propio (`ISender`, `Sender`), pipeline behaviors (`LoggingBehavior`, `ValidationBehavior`), Commands, Queries, Validators, `IProductosReadStore` y `ProductSettings` (stock mínimo configurable). | `Domain`, `FluentValidation.DependencyInjectionExtensions`, `Microsoft.Extensions.Logging.Abstractions` |
| `Productos.Cqrs.Infrastructure` | `ProductosDbContext`, mapeo Fluent API (`ProductoConfiguration`), `ProductoRepository`, `ProductosReadStore`, traducción de error único de PostgreSQL (`NombreProductoDuplicadoException`) y registro de `TimeProvider.System`. | `Application`, `Npgsql.EntityFrameworkCore.PostgreSQL` |
| `Productos.Cqrs.Api` | *Composition Root*, Minimal API (`ProductosEndpoints`), manejo global de excepciones (`GlobalExceptionHandler`), logging estructurado (`SerilogConfiguration`, `RequestLoggingMiddleware`), OpenAPI y Scalar. | `Application`, `Infrastructure`, `Microsoft.AspNetCore.OpenApi`, `Scalar.AspNetCore`, `Serilog.AspNetCore` (+ sinks Seq/Async y enrichers) |

---

## Estructura del repositorio

```text
05-Productos-CQRS/
├── Directory.Build.props               # Configuración común (net10.0, Nullable, ImplicitUsings)
├── Directory.Packages.props            # Central Package Management (versiones de paquetes)
├── Dockerfile                          # Build multi-stage de la imagen
├── Productos.Cqrs.sln
├── README.md
├── helm/
│   └── bootcamp-api/                   # Chart Helm alternativo (ConfigMap + Secret)
│       ├── Chart.yaml
│       ├── README.md
│       ├── values.yaml
│       └── templates/
├── k8s/                                # Manifiestos estáticos (sin Kustomize)
│   ├── README.md                       # Orden de despliegue y Seq
│   ├── configmap.yaml                  # Environment, Serilog, Seq y ProductSettings__MinimumStock
│   ├── deployment.yaml                 # Deployment con downward API para los logs
│   ├── namespace.yaml
│   ├── secret.example.yaml             # Plantilla sin credenciales
│   ├── service.yaml
│   └── seq/                            # Seq (namespace "logging"): PVC, Deployment y Services
└── src/
    ├── Productos.Cqrs.Domain/
    │   ├── Common/
    │   │   └── Entity.cs               # Entidad base (Id) y DomainException
    │   └── Productos/
    │       ├── IProductoRepository.cs  # IProductoRepository e IUnitOfWork
    │       └── Producto.cs             # Agregado raíz y reglas de negocio
    ├── Productos.Cqrs.Application/
    │   ├── Abstractions/
    │   │   ├── Data/IProductosReadStore.cs
    │   │   └── Messaging/Contracts.cs  # IRequest, ICommand, IQuery, ISender, IPipelineBehavior
    │   ├── Behaviors/
    │   │   ├── LoggingBehavior.cs      # Logueo y medición de tiempos con Stopwatch
    │   │   └── ValidationBehavior.cs   # Ejecución automática de validadores FluentValidation
    │   ├── Common/
    │   │   ├── NombreProductoDuplicadoException.cs
    │   │   ├── NotFoundException.cs
    │   │   └── ProductSettings.cs      # Stock mínimo configurable
    │   ├── Messaging/
    │   │   └── Sender.cs               # Despachador con caché de wrappers por tipo
    │   ├── Productos/
    │   │   ├── Commands/
    │   │   │   ├── ActualizarPrecio/
    │   │   │   ├── ActualizarProducto/
    │   │   │   ├── AjustarStock/
    │   │   │   ├── CrearProducto/
    │   │   │   └── EliminarProducto/
    │   │   ├── Queries/
    │   │   │   ├── ListarProductos.cs
    │   │   │   └── ObtenerProducto.cs
    │   │   └── Responses.cs            # ProductoResponse y mapeo ToResponse
    │   └── DependencyInjection.cs
    ├── Productos.Cqrs.Infrastructure/
    │   ├── Persistence/
    │   │   ├── Configurations/ProductoConfiguration.cs
    │   │   ├── ProductoRepository.cs
    │   │   └── ProductosDbContext.cs
    │   ├── ReadModels/
    │   │   └── ProductosReadStore.cs
    │   └── DependencyInjection.cs
    └── Productos.Cqrs.Api/
        ├── Endpoints/
        │   ├── ProductosEndpoints.cs
        │   └── ProductosRequests.cs
        ├── ExceptionHandling/
        │   └── GlobalExceptionHandler.cs
        ├── Logging/
        │   └── SerilogConfiguration.cs  # Sinks asíncronos (consola + Seq) y enrichers
        ├── Middleware/
        │   └── RequestLoggingMiddleware.cs # Una línea por request + X-Correlation-Id
        ├── Properties/launchSettings.json
        ├── Productos.http              # Colección de requests HTTP para pruebas manuales
        ├── Program.cs
        ├── appsettings.json
        └── appsettings.Development.json # Local, ignorado por git y Docker
```

---

## Stack tecnológico

- **.NET 10** (`net10.0`)
- **ASP.NET Core Minimal APIs** + `Microsoft.AspNetCore.OpenApi` (`10.0.15`) + `Scalar.AspNetCore` (`2.20.0`)
- **Entity Framework Core** + `Npgsql.EntityFrameworkCore.PostgreSQL` (`10.0.4`)
- **FluentValidation** (`12.2.0`)
- **PostgreSQL**
- **Serilog** (`11.0.1`) + **Seq** (`9.2.0`): logs estructurados, sinks asíncronos y enrichers
- **Docker** + **Kubernetes (minikube)** con manifiestos estáticos (`k8s/`) y **Helm 3** (`helm/bootcamp-api/` como alternativa)

---

## Requisitos previos y base de datos

1. **[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)**
2. **PostgreSQL** en ejecución.

Este proyecto no utiliza migraciones de EF Core: mapea directamente contra una tabla preexistente `public.products` en la base `bootcamp_db` (referenciada en comentarios del código como `01_create_tables.sql`, script externo a este repositorio).

Si necesitas crear la tabla desde cero, el esquema esperado según `ProductoConfiguration` y `ProductosDbContext` es equivalente a:

```sql
CREATE TABLE IF NOT EXISTS public.products (
    id          INTEGER GENERATED BY DEFAULT AS IDENTITY,
    name        VARCHAR(150) NOT NULL,
    description VARCHAR(500) NULL,
    price       NUMERIC(18, 2) NOT NULL,
    stock       INTEGER NOT NULL,
    created_at  TIMESTAMPTZ NOT NULL,
    updated_at  TIMESTAMPTZ NULL,
    CONSTRAINT pk_products PRIMARY KEY (id),
    CONSTRAINT ck_products_name CHECK (length(btrim(name)) > 0),
    CONSTRAINT ck_products_price CHECK (price >= 0),
    CONSTRAINT ck_products_stock CHECK (stock >= 0)
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_products_name_lower
    ON public.products (lower(name));
```

---

## Configuración y ejecución

### 1. Configurar la cadena de conexión

La API lee `ConnectionStrings:BootcampDb` desde `appsettings.json` (o desde `appsettings.Development.json` / *User Secrets* / variables de entorno). `appsettings.Development.json` está ignorado por git y por Docker (`.dockerignore`), así que no se versiona ni se hornea en la imagen.

En `src/Productos.Cqrs.Api/appsettings.json`:

```json
{
  "ConnectionStrings": {
    "BootcampDb": "Host=localhost;Port=5432;Database=bootcamp_db;Username=bootcamp_user;Password=YOUR_PASSWORD"
  }
}
```

También puedes configurarla con *User Secrets* sin modificar archivos versionados:

```bash
dotnet user-secrets --project src/Productos.Cqrs.Api set "ConnectionStrings:BootcampDb" "Host=localhost;Port=5432;Database=bootcamp_db;Username=bootcamp_user;Password=TU_PASSWORD"
```

### 2. Configurar el stock mínimo

La sección `ProductSettings` define el stock mínimo permitido (en `appsettings.json` vale `0` por defecto):

```json
{
  "ProductSettings": {
    "MinimumStock": 0
  }
}
```

- `MinimumStock` debe ser `>= 0`; si es negativo, la API falla al iniciar.
- Al crear un producto, `stockInicial` debe ser mayor o igual a `MinimumStock` (si no, responde `400`).
- En un ajuste con `cantidad` negativa, el stock resultante no puede quedar por debajo de `MinimumStock` (si no, responde `422`). Las entradas (`cantidad > 0`) no se limitan por este valor.

Se puede sobrescribir sin modificar archivos versionados:

```bash
# Variable de entorno (aplica a cualquier despliegue)
ProductSettings__MinimumStock=5 dotnet run --project src/Productos.Cqrs.Api

# O con User Secrets en desarrollo
dotnet user-secrets --project src/Productos.Cqrs.Api set "ProductSettings:MinimumStock" "5"
```

En Kubernetes y Helm se inyecta como `ProductSettings__MinimumStock` desde el `ConfigMap` (por defecto `1`).

### 3. Compilar y ejecutar

```bash
dotnet restore
dotnet build
dotnet run --project src/Productos.Cqrs.Api
```

Con el perfil por defecto (`Development` en `launchSettings.json`), la aplicación escucha en:

- **API Base URL:** `http://localhost:5105`
- **Scalar UI (documentación interactiva):** `http://localhost:5105/scalar`
- **Documento OpenAPI:** `http://localhost:5105/openapi/v1.json`

---

## Endpoints de la API

Todos los endpoints están agrupados bajo `/api/productos`:

| Método | Ruta | Descripción | Caso de uso CQRS | Respuesta exitosa |
| :--- | :--- | :--- | :--- | :--- |
| `GET` | `/api/productos` | Lista productos (filtro opcional `?nombre=`, búsqueda parcial *case-insensitive*) | `ListarProductosQuery` | `200 OK` |
| `GET` | `/api/productos/{id}` | Obtiene un producto por su `id` | `ObtenerProductoQuery` | `200 OK` |
| `POST` | `/api/productos` | Crea un nuevo producto | `CrearProductoCommand` | `201 Created` |
| `PUT` | `/api/productos/{id}` | Actualiza nombre, descripción y precio | `ActualizarProductoCommand` | `200 OK` |
| `PATCH` | `/api/productos/{id}` | Actualiza únicamente el precio | `ActualizarPrecioCommand` | `200 OK` |
| `PATCH` | `/api/productos/{id}/stock` | Ajusta el stock (`cantidad > 0` entrada, `cantidad < 0` salida) sin quedar por debajo de `ProductSettings:MinimumStock` | `AjustarStockCommand` | `200 OK` |
| `DELETE` | `/api/productos/{id}` | Elimina un producto | `EliminarProductoCommand` | `204 No Content` |

El valor de `ProductSettings:MinimumStock` también condiciona el `stockInicial` del `POST` (ver [Configurar el stock mínimo](#2-configurar-el-stock-mínimo)).

### Ejemplo de payload y respuesta

**Crear producto (`POST /api/productos`):**

```json
{
  "nombre": "Teclado Mecanico",
  "descripcion": "Teclado con switches rojos",
  "precio": 850000,
  "stockInicial": 40
}
```

**Respuesta (`ProductoResponse`):**

```json
{
  "id": 1,
  "nombre": "Teclado Mecanico",
  "descripcion": "Teclado con switches rojos",
  "precio": 850000.00,
  "stock": 40,
  "valorInventario": 34000000.00,
  "fechaCreacion": "2026-11-27T23:55:00+00:00",
  "fechaActualizacion": null
}
```

Puedes probar todos los escenarios (casos exitosos y de error) directamente desde tu IDE utilizando [`src/Productos.Cqrs.Api/Productos.http`](src/Productos.Cqrs.Api/Productos.http).

---

## Reglas de negocio y manejo de errores

`GlobalExceptionHandler` traduce las excepciones a **ProblemDetails (RFC 9457)** diferenciando errores de entrada/formato de las invariantes del dominio:

| Código HTTP | Excepción | Origen |
| :--- | :--- | :--- |
| `400 Bad Request` | `ValidationException` | Reglas de formato en FluentValidation (nombre vacío o > 150 caracteres, descripción > 500, precio fuera de `0..9999999999999999.99` o > 2 decimales, `stockInicial` menor a `ProductSettings:MinimumStock`, ajuste `cantidad == 0`, nombre duplicado detectado previamente). |
| `400 Bad Request` | `NombreProductoDuplicadoException` | Violación de unicidad del índice `ux_products_name_lower` capturada en `ProductosDbContext.SaveChangesAsync`. |
| `404 Not Found` | `NotFoundException` | Producto inexistente para el `id` solicitado. |
| `422 Unprocessable Entity` | `DomainException` | Violación de invariante en el agregado `Producto` (por ejemplo, descontar más stock del disponible, dejar saldo negativo o quedar por debajo del stock mínimo configurado). |
| `500 Internal Server Error` | Cualquier otra excepción | Errores no controlados (registrados en log). |

---

## Logging estructurado (Serilog + Seq)

Los logs son datos estructurados (no texto) y se envían de forma **asíncrona** a dos destinos: consola (`kubectl logs`) y **Seq** (búsqueda centralizada).

| Pieza | Dónde |
| :--- | :--- |
| Configuración de Serilog, sinks y enrichers | `src/Productos.Cqrs.Api/Logging/SerilogConfiguration.cs` |
| Middleware centralizado (1 línea por request, `X-Correlation-Id`) | `src/Productos.Cqrs.Api/Middleware/RequestLoggingMiddleware.cs` |
| Errores → ProblemDetails + resumen del fallo en el log | `src/Productos.Cqrs.Api/ExceptionHandling/GlobalExceptionHandler.cs` |
| Trazas por command/query (Debug) | `src/Productos.Cqrs.Application/Behaviors/LoggingBehavior.cs` |
| Manifiestos de Seq para minikube | [`k8s/seq/`](k8s/seq/) |

**Niveles**

| Nivel | Uso en este proyecto |
| :--- | :--- |
| `Debug` | Detalle de desarrollo: inicio de request, command/query ejecutado, excepciones controladas |
| `Information` | Flujo normal: request 2xx/3xx, producto creado/actualizado/eliminado, arranque |
| `Warning` | Situación anómala: respuestas 4xx (validación, regla de dominio, 404) con su motivo |
| `Error` | Fallos: 5xx con stack trace (el stack se registra una sola vez) |
| `Fatal` | La aplicación no puede arrancar (por ejemplo, falta la cadena de conexión) |

**Propiedades en cada evento** (filtrables en Seq): `Application`, `Environment`, `Version`, `MachineName` (= nombre del pod), `PodName`, `PodNamespace`, `NodeName`, `PodIp`, `ThreadId`, `ProcessId`, `CorrelationId`, `RequestHost`, `ClientIp`, `UserAgent`, `RequestMethod`, `RequestPath`, `StatusCode`, `ElapsedMs`, `Endpoint`. Los datos del pod llegan por *downward API* en el Deployment. No se registran cuerpos de request/response.

**Configuración** (appsettings o variables de entorno): `Serilog__MinimumLevel__Default` (`Debug|Information|Warning|Error|Fatal`), `Seq__ServerUrl` (vacío = solo consola) y `Seq__ApiKey`.

**Probar con Seq en minikube**

```bash
kubectl apply -f k8s/seq/
minikube service seq-ui -n logging --url          # abre la UI de Seq
kubectl -n logging port-forward svc/seq 5341:5341 # solo si la API corre fuera del cluster (dotnet run)
```

En Seq, ejemplos de filtros: `@Level = 'Warning'`, `StatusCode >= 500`, `PodName = 'productos-api-...'`, `CorrelationId = 'demo-123'`.

---

## Despliegue en Kubernetes (minikube)

Los manifiestos están en [`k8s/`](k8s/) y despliegan la API en el namespace `productos-cqrs` usando manifiestos **estáticos** (sin Kustomize). El orden de aplicación y el detalle de Seq están en [`k8s/README.md`](k8s/README.md). Como alternativa, el chart [`helm/bootcamp-api/`](helm/bootcamp-api/) empaqueta el mismo servicio (su README lo instala en el namespace `bootcamp`).

- **`productos-api`**: la API (imagen local `centu909/bootcamp-clt-api:1.0`), con `startup/readiness/liveness` probes apuntando a `GET /health`, la cadena de conexión inyectada por Secret (`ConnectionStrings__BootcampDb`) y la *downward API* (`POD_NAME`, `POD_NAMESPACE`, `NODE_NAME`, `POD_IP`) para enriquecer los logs.
- **ConfigMap `bootcamp-api-config`**: define `ASPNETCORE_ENVIRONMENT`, `ASPNETCORE_HTTP_PORTS`, niveles de Serilog (`Serilog__MinimumLevel__*`), la URL interna de Seq (`Seq__ServerUrl`) y `ProductSettings__MinimumStock` (por defecto `1`). Los cambios en el ConfigMap no recargan los pods solos: hay que reiniciar el Deployment con `kubectl -n productos-cqrs rollout restart deploy/productos-api`.
- **Seq**: se instala aparte con `kubectl apply -f k8s/seq/` (namespace `logging`). La API le envía los logs a `http://seq.logging.svc.cluster.local:5341`.
- **PostgreSQL local**: se accede como `host.minikube.internal:5432` (el host visto desde el clúster).
- **Secret `api-db`**: no está versionado; se crea con `kubectl create secret` (ver [`k8s/README.md`](k8s/README.md)). Hay una plantilla sin credenciales en [`k8s/secret.example.yaml`](k8s/secret.example.yaml).

> `host.minikube.internal` es la dirección con la que los pods alcanzan la PC anfitriona bajo minikube + Docker Desktop. El tráfico llega a PostgreSQL como `127.0.0.1`, por lo que alcanza con las reglas `host ... 127.0.0.1/32` de `pg_hba.conf`.

### Requisitos

- Clúster de minikube en ejecución (`kubectl get nodes` → `Ready`).
- Docker Desktop en ejecución (para construir/cargar la imagen).
- **PostgreSQL local** escuchando en `localhost:5432`, con la base `bootcamp_db`, el usuario `bootcamp_user` y la tabla `public.products` (esquema de la sección [Requisitos previos](#requisitos-previos-y-base-de-datos)).

Si tu PostgreSQL local usa otro usuario, contraseña o base, cambiá los valores del `--from-literal` al crear el Secret `api-db`.

### Desplegar

```bash
# 1. Seq (logs centralizados)
kubectl apply -f k8s/seq/

# 2. Construir y cargar la imagen en minikube
docker build -t centu909/bootcamp-clt-api:1.0 .
minikube image load centu909/bootcamp-clt-api:1.0

# 3. Namespace + Secret (no se versiona)
kubectl apply -f k8s/namespace.yaml
kubectl -n productos-cqrs create secret generic api-db \
  --from-literal=ConnectionStrings__BootcampDb="Host=host.minikube.internal;Port=5432;Database=bootcamp_db;Username=bootcamp_user;Password=TU_PASSWORD" \
  --dry-run=client -o yaml | kubectl apply -f -

# 4. ConfigMap + Deployment + Service
kubectl apply -f k8s/configmap.yaml
kubectl apply -f k8s/deployment.yaml
kubectl apply -f k8s/service.yaml
```

> No uses `kubectl apply -f k8s/` completo: incluiría `secret.example.yaml` y sobreescribiría el Secret real con `REPLACE_ME`.

> `imagePullPolicy: IfNotPresent` + un tag fijo (`1.0`) hacen que el pod use la imagen cargada localmente. Si reconstruís con el mismo tag, reiniciá el deployment: `kubectl -n productos-cqrs rollout restart deploy/productos-api`.

> Si venís de la versión anterior que desplegaba PostgreSQL en el clúster, borrá esos recursos una sola vez: `kubectl -n productos-cqrs delete deploy/postgres svc/postgres pvc/postgres-data cm/postgres-initdb secret/postgres-credentials`. El PVC contiene datos viejos que ya no se usan.

### Acceder a la API

El `Service` es `ClusterIP`; para exponerlo en tu máquina:

```bash
kubectl -n productos-cqrs port-forward svc/productos-api 8080:80
```

- API: `http://localhost:8080/api/productos`
- Scalar: `http://localhost:8080/scalar`
- Health: `http://localhost:8080/health`

### Operación

```bash
kubectl -n productos-cqrs get pods,svc
kubectl -n productos-cqrs logs deploy/productos-api -f
kubectl -n productos-cqrs describe pod -l app=productos-api
```

Para borrar el despliegue: `kubectl delete namespace productos-cqrs`. El PostgreSQL y los datos locales **no se tocan**.

> El Secret `api-db` ya no se versiona: se crea con `kubectl create secret` desde la contraseña real. Aun así, para un entorno real usá Sealed Secrets / External Secrets y cambiá `ASPNETCORE_ENVIRONMENT` a `Production`.

### Alternativa: Helm

El chart [`helm/bootcamp-api/`](helm/bootcamp-api/) parametriza `ConfigMap` (niveles de Serilog, URL de Seq y stock mínimo), `Secret`, `Service`, probes y recursos. Su README tiene el detalle; resumen:

```bash
helm upgrade --install bootcamp-api helm/bootcamp-api \
  -n bootcamp \
  --set configMap.minimumStock=5 \
  --set-string configMap.seqServerUrl=http://seq.logging.svc.cluster.local:5341 \
  --wait

kubectl rollout restart deployment bootcamp-api -n bootcamp
kubectl -n bootcamp port-forward service/bootcamp-api 8080:80
```

El Secret `bootcamp-api-secret` se crea fuera de Helm (`secret.create=false` por defecto) para no versionar credenciales. Si preferís que Helm lo cree, usá `--set secret.create=true --set secret.connectionString='...'` (no recomendado para entornos reales).

### Rotación de credenciales

Si la contraseña de `bootcamp_user` estuvo versionada en algún momento, considerala comprometida. Rotala en PostgreSQL:

```sql
ALTER USER bootcamp_user WITH PASSWORD 'nueva_password';
```

Después actualizá el Secret `api-db` (`kubectl -n productos-cqrs create secret ...`) y tu `appsettings.Development.json` local (o User Secrets) para desarrollo. Si además querés borrarla del historial, usá `git filter-repo` y force-push coordinado con el resto de los clones.

