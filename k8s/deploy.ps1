# Build de la imagen, carga en el nodo de minikube y despliegue de los manifiestos.
# No requiere el CLI de minikube: usa `ctr` dentro del contenedor del nodo.
# La base de datos NO se despliega en el cluster: se usa el PostgreSQL local de la PC.
#
# Uso:  ./k8s/deploy.ps1            (build + deploy)
#       ./k8s/deploy.ps1 -SkipBuild (solo redeploy de manifiestos)
param(
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'

$Image    = 'centu909/bootcamp-clt-api:1.0'
$Node     = 'minikube'
$Namespace = 'productos-cqrs'
$Tar      = Join-Path $env:TEMP 'bootcamp-clt-api.tar'

Write-Host '==> Verificando PostgreSQL local (localhost:5432)' -ForegroundColor Cyan
if (-not (Test-NetConnection -ComputerName localhost -Port 5432 -InformationLevel Quiet)) {
    throw 'No hay un PostgreSQL escuchando en localhost:5432. Iniciá el servicio local antes de desplegar.'
}

if (-not $SkipBuild) {
    Write-Host "==> Construyendo imagen $Image" -ForegroundColor Cyan
    docker build -t $Image .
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
