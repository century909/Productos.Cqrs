# Despliegue en Kubernetes

Los archivos de esta carpeta son los manifiestos estaticos usados para explicar `Namespace`, `ConfigMap`,
`Secret`, `Deployment` y `Service`.

Para despliegues parametrizables por entorno se recomienda el chart de
[`helm/bootcamp-api`](../helm/bootcamp-api/README.md), que evita duplicar manifiestos y permite ejecutar
`helm upgrade --install` con distintos archivos de valores.

## 1. Instalar Seq (logs centralizados)

Seq corre en el namespace `logging` y es independiente de la API:

```bash
kubectl apply -f k8s/seq/
minikube service seq-ui -n logging --url   # abre la UI de Seq
```

La API le envia los logs a `http://seq.logging.svc.cluster.local:5341` (definido en el `ConfigMap`).
Si la API corre fuera del cluster (`dotnet run`), reenviá la ingesta al host:

```bash
kubectl -n logging port-forward svc/seq 5341:5341
```

## 2. Construir y cargar la imagen

```bash
docker build -t centu909/bootcamp-clt-api:1.0 .
minikube image load centu909/bootcamp-clt-api:1.0
```

## 3. Crear el namespace y el Secret

El Secret no se versiona. Se crea a partir de la contraseña real de PostgreSQL:

```bash
kubectl apply -f k8s/namespace.yaml

kubectl -n productos-cqrs create secret generic api-db \
  --from-literal=ConnectionStrings__BootcampDb="Host=host.minikube.internal;Port=5432;Database=bootcamp_db;Username=bootcamp_user;Password=TU_PASSWORD" \
  --dry-run=client -o yaml | kubectl apply -f -
```

[`secret.example.yaml`](secret.example.yaml) es solo una plantilla de referencia (contiene `REPLACE_ME`).

## 4. Aplicar ConfigMap, Deployment y Service

```bash
kubectl apply -f k8s/configmap.yaml
kubectl apply -f k8s/deployment.yaml
kubectl apply -f k8s/service.yaml
```

> No uses `kubectl apply -f k8s/` completo: incluiria `secret.example.yaml` y sobreescribiria el Secret real
> con el valor `REPLACE_ME`.

Los cambios en el `ConfigMap` no recargan los pods solos:

```bash
kubectl -n productos-cqrs rollout restart deploy/productos-api
```

## 5. Acceder a la API

```bash
kubectl -n productos-cqrs port-forward svc/productos-api 8080:80
```

- API: `http://localhost:8080/api/productos`
- Scalar: `http://localhost:8080/scalar`
- Health: `http://localhost:8080/health`

## 6. Operar

```bash
kubectl -n productos-cqrs get pods,svc
kubectl -n productos-cqrs logs deploy/productos-api -f
kubectl -n productos-cqrs describe pod -l app=productos-api
```

Para borrar el despliegue: `kubectl delete namespace productos-cqrs`. El PostgreSQL local y los datos no se tocan.
