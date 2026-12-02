# Build de la imagen, carga en el nodo de minikube y despliegue de los manifiestos.
# No requiere el CLI de minikube: usa `ctr` dentro del contenedor del nodo.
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

Write-Host '==> Esperando rollout de PostgreSQL' -ForegroundColor Cyan
kubectl -n $Namespace rollout status deploy/postgres --timeout=180s
Write-Host '==> Esperando rollout de la API' -ForegroundColor Cyan
kubectl -n $Namespace rollout status deploy/productos-api --timeout=180s

kubectl -n $Namespace get pods,svc

Write-Host ''
Write-Host 'Listo. Para acceder a la API:' -ForegroundColor Green
Write-Host "  kubectl -n $Namespace port-forward svc/productos-api 8080:80"
Write-Host '  http://localhost:8080/api/productos'
Write-Host '  http://localhost:8080/scalar'
