# DevOps — TF: DO1, DO2 y respaldo PostgreSQL

## Alcance

Archivos de CI/CD y respaldo sobre la rama develop entregada. No se modifica código C#, migraciones, pruebas, Postman, Swagger, eventos ni el workflow de monitoreo (DO4). El ZIP conserva el repositorio completo sin la carpeta .git (como el ZIP de origen).

## DO1 — CI de la API

`.github/workflows/api-ci.yml` ejecuta restore, build Release, pruebas de los tres proyectos de la solución `HipoSim.FinancialEngine.sln` con .NET 9 y compilación de la imagen Docker. Se ejecuta en pull requests y pushes a develop y main, y manualmente desde Actions cuando el workflow esté disponible en la rama predeterminada. Publica resultados TRX como artefacto. No usa secretos de producción.

Desde la raíz, en PowerShell:

```powershell
dotnet restore HipoSim.FinancialEngine.sln
dotnet build HipoSim.FinancialEngine.sln -c Release --no-restore
dotnet test HipoSim.FinancialEngine.sln -c Release --no-build --no-restore
docker build -t hiposim-api:ci .
```

Para subir: en tu clon actualizado, crea `feature/tf-api-devops` desde develop y copia únicamente estos cuatro archivos desde el ZIP: `.github/workflows/api-ci.yml`, `render.yaml`, `tools/backup_render_db.py` y `docs/devops-release.md`. No sobrescribas cambios posteriores de tus compañeros. Si render.yaml cambió, aplica únicamente la sustitución del disparador.

```powershell
git switch develop
git pull --ff-only origin develop
git switch -c feature/tf-api-devops
# Copiar los cuatro archivos del ZIP respetando sus rutas.
git status --short
git add .github/workflows/api-ci.yml render.yaml tools/backup_render_db.py docs/devops-release.md
git diff --cached --stat
git commit -m "ci(api): configure build, deployment and database backup"
git push -u origin feature/tf-api-devops
```

Abre PR hacia develop. Revisa el check `Build and test API`, descarga `api-test-results` y exige el check mediante protección de ramas si tienes permisos. Coordina el merge develop → main con Jhoan.

## DO2 — Render

El Blueprint mantiene `branch: main`, `Dockerfile`, `/health` y las variables y base existentes. Se reemplaza `autoDeploy: true` por `autoDeployTrigger: checksPass`. No requiere deploy hook ni API key. En el servicio existente hiposim-api de Render verifica Settings → Branch: main → Auto-Deploy: After CI Checks Pass **antes** del merge a main; sincroniza el Blueprint si corresponde. No crees otro servicio. Así se evita que el primer merge dispare un despliegue con el ajuste anterior. Verifica conexión de GitHub y que Render detecte los checks del commit. Un check fallido o la ausencia de checks impiden el despliegue automático. Coordina el respaldo antes del merge porque las migraciones se ejecutan al arrancar.

Tras el merge autorizado, revisa Actions y Events de Render; comprueba SHA del commit y el estado del despliegue. Comprueba:

```powershell
curl.exe -f https://hiposim-api.onrender.com/health
```

El endpoint health solo indica disponibilidad de la API, no conexión a la base; la verificación siguiente es independiente.

Referencias: https://render.com/docs/deploys y https://render.com/docs/blueprint-spec

## Verificar y respaldar PostgreSQL

Instala Python 3.11+ y los clientes PostgreSQL 18 (`psql`, `pg_dump`, `pg_restore`) en PATH. El Blueprint especifica 18; confirma la versión real en Render y usa un cliente compatible. En el servicio de base de datos existente revisa estado, versión, fecha de expiración y conexión a la API. Usa la External Database URL desde una estación autorizada, restringiendo el acceso de red. No expongas credenciales.

```powershell
python tools/backup_render_db.py --verify-only
python tools/backup_render_db.py
```

Introduce la URL en el prompt oculto (no en la línea de comandos). Se inspecciona conexión, versión y presencia de tablas administrativas y de eventos. Si alguna tabla aparece como ausente, revisa las migraciones con su responsable; se permite respaldar el esquema anterior al despliegue. El respaldo completo en formato custom se guarda fuera del repositorio, por defecto en `~/hiposim-private-backups`, con SHA-256 y verificación de lectura con pg_restore. Usa almacenamiento cifrado y permisos privados; prefiere TLS verify-full con CA configurada. No se muestran registros de usuarios ni se modifica la base remota.

Restauración de prueba: usa una instancia PostgreSQL local aislada y una base nueva vacía, nunca la de Render. Ajusta el puerto y el nombre si ya existe:

```powershell
createdb -h localhost -p 5432 -U postgres hiposim_restore_check
pg_restore --exit-on-error --no-owner --no-privileges -h localhost -p 5432 -U postgres -d hiposim_restore_check "RUTA_PRIVADA_DEL_ARCHIVO.dump"
psql -h localhost -p 5432 -U postgres -d hiposim_restore_check -c '\dt'
```

Compara esquema y conteos autorizados. Mantén la copia restaurada aislada y elimina de forma segura cuando ya no sea necesaria. Guarda evidencia de CI, SHA, estado del despliegue, versión PostgreSQL, tablas, tamaño y hash del respaldo y restauración, sin datos personales ni secretos.

Referencia: https://render.com/docs/postgresql-backups

## Estado de comprobación

El paquete no ejecuta GitHub Actions ni despliega, no hace merge y no accede a la base remota. La validación de archivos y las pruebas simuladas del script no sustituyen el build .NET, el despliegue y una restauración real.
