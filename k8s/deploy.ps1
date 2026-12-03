# Build de la imagen, carga en el nodo de minikube y despliegue de los manifiestos.
# No requiere el CLI de minikube: usa `ctr` dentro del contenedor del nodo.
# La base de datos NO se despliega en el cluster: se usa el PostgreSQL local de la PC.
#
# El Secret "api-db" NO esta en el repo. Este script lo crea/actualiza a partir de:
#   1) la variable de entorno BOOTCAMP_DB_PASSWORD, o
#   2) un prompt seguro si la variable no esta definida.
#
# Uso:  $env:BOOTCAMP_DB_PASSWORD = 'tu-password'; ./k8s/deploy.ps1
#       ./k8s/deploy.ps1 -SkipBuild
#       ./k8s/deploy.ps1 -DbUser otro_usuario -DbName otra_base -DbPort 5433
param(
    [switch]$SkipBuild,
    [string]$DbHost = 'host.minikube.internal',
    [int]$DbPort = 5432,
    [string]$DbName = 'bootcamp_db',
    [string]$DbUser = 'bootcamp_user'
)

# Docker y kubectl escriben progreso por stderr; con 'Stop' PowerShell aborta
# aunque el comando termine bien. Cada comando nativo valida $LASTEXITCODE.
$ErrorActionPreference = 'Continue'

$Image    = 'centu909/bootcamp-clt-api:1.0'
$Node     = 'minikube'
$Namespace = 'productos-cqrs'
$Tar      = Join-Path $env:TEMP 'bootcamp-clt-api.tar'

# Npgsql interpreta ';' como separador de pares clave=valor: si un valor lo
# contiene, hay que entrecomillarlo (y duplicar las comillas internas).
function Format-ConnValue([string]$value) {
    if ($value -match '[;"]') {
        return '"' + ($value -replace '"', '""') + '"'
    }
    return $value
}

Write-Host "==> Verificando PostgreSQL local (localhost:$DbPort)" -ForegroundColor Cyan
if (-not (Test-NetConnection -ComputerName localhost -Port $DbPort -InformationLevel Quiet)) {
    throw "No hay un PostgreSQL escuchando en localhost:$DbPort. Iniciá el servicio local antes de desplegar."
}

if (-not $SkipBuild) {
    Write-Host "==> Construyendo imagen $Image" -ForegroundColor Cyan
    # cmd /c evita que PowerShell trate el progreso de Docker (stderr) como error.
    cmd /c "docker build -t $Image . 2>&1"
    if ($LASTEXITCODE -ne 0) { throw 'docker build fallo' }

    Write-Host '==> Exportando y cargando la imagen en el nodo de minikube' -ForegroundColor Cyan
    docker save -o $Tar $Image
    if ($LASTEXITCODE -ne 0) { throw 'docker save fallo' }

    # /tmp del nodo es tmpfs; usamos /home/docker (volumen persistente).
    docker cp $Tar "${Node}:/home/docker/bootcamp-clt-api.tar"
    if ($LASTEXITCODE -ne 0) { throw 'docker cp fallo' }

    docker exec $Node ctr -n k8s.io images import /home/docker/bootcamp-clt-api.tar
    if ($LASTEXITCODE -ne 0) { throw 'ctr import fallo' }

    docker exec $Node rm -f /home/docker/bootcamp-clt-api.tar | Out-Null
    Remove-Item $Tar -ErrorAction SilentlyContinue
}

# El Secret no se escribe a disco: se genera en memoria y se aplica por stdin.
if ([string]::IsNullOrWhiteSpace($env:BOOTCAMP_DB_PASSWORD)) {
    $secure = Read-Host "Contraseña de PostgreSQL para '$DbUser' (no se muestra)" -AsSecureString
    $password = [System.Net.NetworkCredential]::new('', $secure).Password
}
else {
    $password = $env:BOOTCAMP_DB_PASSWORD
}
if ([string]::IsNullOrWhiteSpace($password)) {
    throw 'La contraseña de PostgreSQL no puede estar vacía.'
}

$connectionString = "Host=$(Format-ConnValue $DbHost);Port=$DbPort;Database=$(Format-ConnValue $DbName);Username=$(Format-ConnValue $DbUser);Password=$(Format-ConnValue $password)"

Write-Host '==> Asegurando el namespace' -ForegroundColor Cyan
kubectl create namespace $Namespace --dry-run=client -o yaml | kubectl apply -f -
if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear/verificar el namespace' }

Write-Host '==> Creando/actualizando el Secret api-db' -ForegroundColor Cyan
$secretYaml = @"
apiVersion: v1
kind: Secret
metadata:
  name: api-db
  namespace: $Namespace
type: Opaque
data:
  ConnectionStrings__BootcampDb: $([Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($connectionString)))
"@
$secretYaml | kubectl apply -f -
if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear/actualizar el Secret api-db' }

Write-Host '==> Aplicando manifiestos' -ForegroundColor Cyan
kubectl apply -k k8s
if ($LASTEXITCODE -ne 0) { throw 'kubectl apply fallo' }

# Los cambios en un Secret no reinician el pod por si solos; forzamos el rollout
# para que `envFrom` tome la cadena de conexión actualizada.
Write-Host '==> Reiniciando la API para aplicar el Secret' -ForegroundColor Cyan
kubectl -n $Namespace rollout restart deploy/productos-api
if ($LASTEXITCODE -ne 0) { throw 'kubectl rollout restart fallo' }

Write-Host '==> Esperando rollout de la API' -ForegroundColor Cyan
kubectl -n $Namespace rollout status deploy/productos-api --timeout=180s

kubectl -n $Namespace get pods,svc

Write-Host ''
Write-Host 'Listo. Para acceder a la API:' -ForegroundColor Green
Write-Host "  kubectl -n $Namespace port-forward svc/productos-api 8080:80"
Write-Host '  http://localhost:8080/api/productos'
Write-Host '  http://localhost:8080/scalar'
