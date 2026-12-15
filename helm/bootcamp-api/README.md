# Chart Helm de Bootcamp API

Este chart despliega la API en Kubernetes parametrizando su configuracion via `ConfigMap`
(`ProductSettings__MinimumStock`, niveles de Serilog y URL de Seq) y `Secret`.

## Validar plantillas localmente

```bash
helm lint helm/bootcamp-api
helm template bootcamp-api helm/bootcamp-api --namespace bootcamp --set configMap.minimumStock=5
```

## Desplegar / Actualizar en el namespace `bootcamp`

1. Instalar Seq (si aun no existe) y crear el namespace y el Secret de base de datos:

```bash
kubectl apply -f k8s/seq/

kubectl create namespace bootcamp --dry-run=client -o yaml | kubectl apply -f -
kubectl -n bootcamp create secret generic bootcamp-api-secret \
  --from-literal='ConnectionStrings__BootcampDb=Host=host.minikube.internal;Port=5432;Database=bootcamp_db;Username=bootcamp_user;Password=TU_PASSWORD' \
  --dry-run=client -o yaml | kubectl apply -f -
```

2. Instalar o actualizar con Helm. El stock minimo y la URL de Seq se parametrizan desde `values.yaml`:

```bash
helm upgrade --install bootcamp-api helm/bootcamp-api \
  -n bootcamp \
  --set configMap.minimumStock=5 \
  --set-string configMap.seqServerUrl=http://seq.logging.svc.cluster.local:5341 \
  --wait
```

Los niveles de log se cambian con `configMap.serilogMinimumLevel` (`Debug|Information|Warning|Error|Fatal`) y los
overrides con `configMap.serilogMicrosoftAspNetCore`, `configMap.serilogEntityFrameworkCore` y `configMap.serilogSystem`.

3. Reiniciar el Deployment para que los pods tomen el nuevo valor del ConfigMap:

```bash
kubectl rollout restart deployment bootcamp-api -n bootcamp
```

4. Probar la API con port-forward:

```bash
kubectl -n bootcamp port-forward service/bootcamp-api 8080:80
```
