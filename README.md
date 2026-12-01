# Mercaderismo .NET + Angular

Sistema de mercaderismo (plan de visitas y marcación con GPS y foto) hecho con **ASP.NET Core + SQL Server** (API) y **Angular** (panel del analista y, después, la zona del mercaderista como PWA). Proyecto de práctica de los stacks que piden las vacantes de Guayaquil.

> **Documentación completa y explicada paso a paso: [`docs/DOCUMENTACION.md`](docs/DOCUMENTACION.md)** (decisiones, conceptos, pruebas, riesgos pendientes). Léela antes de seguir.

## Arrancar en una máquina nueva

**Requisitos:** .NET SDK 10, SQL Server Express (instancia `SQLEXPRESS`; cualquier SQL Server sirve), Node 20+.

```bash
git clone <este repositorio> && cd mercaderismo-dotnet

# 1) Clave del JWT (OBLIGATORIA: sin ella la API se niega a arrancar). Se guarda fuera del repositorio, por máquina.
dotnet user-secrets set "Jwt:Clave" "pon-aqui-un-texto-aleatorio-largo-de-mas-de-32-caracteres" --project src/Mercaderismo.Api

# 2) Si tu SQL Server NO es .\SQLEXPRESS con autenticación de Windows, cambia la cadena de conexión SIN tocar el repositorio:
dotnet user-secrets set "ConnectionStrings:Mercaderismo" "Server=TU_SERVIDOR;Database=MercaderismoDb;Trusted_Connection=True;TrustServerCertificate=True" --project src/Mercaderismo.Api

# 3) API (en modo Development crea la base, aplica los scripts SQL y siembra datos de ejemplo)
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Mercaderismo.Api --no-launch-profile --urls http://localhost:5080
#    PowerShell: $env:ASPNETCORE_ENVIRONMENT="Development"; dotnet run --project src/Mercaderismo.Api --no-launch-profile --urls http://localhost:5080

# 4) Web, en otra terminal
cd web && npm install && npx ng serve        # http://localhost:4200  (reenvía /api a la API del 5080)
```

En Windows, **doble clic en `iniciar.cmd`** hace los pasos 3 y 4 y abre el navegador (usa PowerShell con `-ExecutionPolicy Bypass`; si una directiva de grupo lo bloquea, usa los comandos de arriba).

**Usuarios de ejemplo (solo desarrollo, datos inventados):** `analista` / `analista1234` (panel), `admin` / `admin1234`, `merca_test` / `test1234` (mercaderista). Swagger: http://localhost:5080/swagger

> **PowerShell bloqueado** (error «la ejecución de scripts está deshabilitada»): usa `npm.cmd` / `npx.cmd` en lugar de `npm` / `npx`, o ejecuta desde Git Bash / CMD.

## Pruebas

```bash
dotnet test                                   # 138 pruebas unitarias (dominio + aplicación)
cd web && npx ng test --watch=false           # 14 pruebas del frontend (Vitest)
node tests/e2e/e2e-admin.mjs                  # 69 escenarios de punta a punta (con la API corriendo)
```
El login permite 10 intentos por minuto por IP: si ejecutas el script de punta a punta dos veces seguidas, la segunda puede recibir 429.

## Probar la PWA (instalable, sin conexión)

`ng serve` no sirve (el service worker está apagado en desarrollo). Compila y sirve la versión de producción:
```bash
cd web && npx ng build && node servir-pwa.mjs     # http://localhost:4200
```
En el celular, por cable USB: `adb reverse tcp:4200 tcp:4200` y abre `http://localhost:4200` (en `localhost` la cámara y el GPS funcionan). La instalación como app completa requiere una dirección **HTTPS pública** (ver el paso 11 de la documentación).

## Dónde quedó el proyecto y qué sigue

Hecho: API completa (app del mercaderista + panel del analista) preparada para marcar **sin conexión** (reintentos idempotentes y hora de captura), panel del analista en Angular (asignación de rutas con vista previa, locales, revisión de marcaciones con foto) y la web instalable con aviso de versión nueva.

**Siguiente paso:** la zona del mercaderista (`/app`), *offline-first*: base local (IndexedDB) con cola de marcaciones `PENDIENTE_ENVIO`, plan de hoy, marcar con cámara y GPS, y el mapa con ruta. **Antes de darla por buena hay que cubrir la lista de control de riesgos** de la documentación (en especial: el navegador puede borrar los datos guardados). También pendiente: pruebas de integración en C# y de extremo a extremo con Playwright, GitHub Actions y publicar en Azure con HTTPS.

## Estructura

```
src/Mercaderismo.Domain          reglas del negocio (sin dependencias)
src/Mercaderismo.Application     casos de uso e interfaces
src/Mercaderismo.Infrastructure  SQL Server (EF Core + Dapper), scripts versionados (DbUp), JWT, archivos
src/Mercaderismo.Api             controladores HTTP, Swagger
tests/                           pruebas unitarias (xUnit) y de punta a punta (Node)
web/                             Angular 22 (panel + PWA)
docs/DOCUMENTACION.md            documentación explicada
```
