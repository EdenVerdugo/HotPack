---
name: hotpack
description: Cómo usar las librerías HotPack (.NET 8) - Result/Result<T>/ResultList<T>, acceso a SQL Server con Conexion (SqlClient async) y ConexionOdbc, transacciones, AutoMapper ResultBuilder, AppConfiguration, Log, MailSender, Castable y extensiones. Actívalo al escribir o revisar código C# que use o dependa de HotPack, o al modificar este repositorio.
---

# HotPack

Librería .NET 8 de utilidades con contrato de respuesta común `Result`. Detalle completo de la API: `docs/referencia.md` (léelo antes de usar un método que no conozcas). Hallazgos conocidos: `REVISION.md`.

## Paquetes

| Paquete | Contenido |
|---|---|
| `HotPack` | Núcleo sin BD: `Result`, `Castable`, `AppConfiguration`, `Globals`, `Log`, `MailSender`, `Encrypter`, extensiones y helpers |
| `HotPack.Database` | `Conexion` (SqlClient, async), `ConexionOdbc` (sync), parámetros, transacciones |
| `HotPack.AutoMapper` | `ResultBuilder`: `Result<M>` → `Result<T>` |

Build: `dotnet build src/HotPack/HotPack.sln`. Tests: `dotnet test src/HotPack.Database.Tests` (integración usa LocalDB; se omiten sin SQL Server).

## Dónde obtener las librerías

Repo: https://github.com/EdenVerdugo/HotPack — Releases: https://github.com/EdenVerdugo/HotPack/releases (no está en nuget.org; solo GitHub Releases).

Cada release trae: `HotPack-<versión>-dlls.zip` (`HotPack.dll`, `HotPack.Database.dll`, `HotPack.AutoMapper.dll` + pdb) y `HotPack*.nupkg`. Dependencias van declaradas en los `.nupkg`; con DLLs sueltas hay que agregarlas a mano (SqlClient 5.2.3, System.Data.Odbc 8, AutoMapper 13.0.1).

Instalar en otro proyecto (opción NuGet, recomendada):
```
gh release download --repo EdenVerdugo/HotPack --pattern "*.nupkg" --dir ./libs   # última versión
dotnet nuget add source ./libs --name HotPackLocal
dotnet add package HotPack            # y/o HotPack.Database, HotPack.AutoMapper
```
Versión concreta: añadir el tag (`gh release download v2026.12.11.1 …`) y `--version <v sin 'v'>` en `dotnet add package`. Ver versiones: `gh release list --repo EdenVerdugo/HotPack`.

Opción DLLs: `gh release download --repo EdenVerdugo/HotPack --pattern "*-dlls.zip"`, descomprimir y `<Reference Include="HotPack"><HintPath>libs\HotPack.dll</HintPath></Reference>` (o `dotnet add reference`). Si `gh` no está disponible, bajar desde la página de Releases.

Si el repo es privado, requiere `gh auth login`. Para compilar desde fuente: `git clone` + `dotnet build src/HotPack/HotPack.sln` (salida `dist/<Config>/net8.0/`).

## Contrato `Result`

`HotPack.Classes`: `Result` (`Value` bool éxito, `Message`, `Code`, `Data`, `Bag`), `Result<T>`, `ResultList<T>` (= `Result<List<T>>`).
- Éxito/fallo SIEMPRE por `Value`; revisar `if (!r.Value)` antes de usar `Data`.
- `Result<T>.Create(true, "OK", data)` / `Create(ex)`; `Map<M>(fn)` y `Cast<M>()` conservan Value/Message/Code/Bag.

## Acceso a datos (patrón principal)

```csharp
using HotPack.Database;
var db = new Conexion(cs);                       // abre/cierra conexión por llamada

var defaults = new ConexionParametersBuilder();  // reutilizable
defaults.AddDefaultOutputParam("pResultado", ConexionDbType.Bit);    // -> Result.Value
defaults.AddDefaultOutputParam("pMsg", ConexionDbType.VarChar, 300); // -> Result.Message

var p = defaults.CreateDefault();                // copia nueva
p.Add("pCodSucursal", ConexionDbType.Int, 9);
p.AddOutput("pTotal", ConexionDbType.Int, "total");  // -> r.Bag["total"] (solo con alias)

var r = await db.ExecuteWithResultsAsync<Articulo>("ProcCatArticulosCon", p);
if (!r.Value) return r.Message;
```

Reglas clave:
- OUTPUT se mapea por nombre (exacto o que *contenga*, sin mayúsculas): `pResultado`→Value, `pMsg`/`pMensaje`→Message, `pCodigo`→Code. Otros OUTPUT solo van al `Bag` si tienen `bagAlias`. Sin OUTPUT de resultado: `Value=true`.
- `commandType` se autodetecta: nombre solo = stored procedure; cualquier otra cosa (`select…`, `update…`) = texto SQL con `@param`.
- Métodos (`ConexionBase`): `ExecuteAsync`, `ExecuteWithResultsAsync<T>` (lista), `…(row => …)` (callback `ConexionCastableRow`), `…(DataTable)`, `ExecuteToObjectAsync<T>` (1ª fila), `ExecuteScalarAsync<T>` (`Result<T>`), `ExecuteScalarValueAsync<T>` (valor directo; lanza `ConexionResultException` si `Value==false`), `ExecuteWithMultipleResultsAsync` (varios recordsets con `ConexionMultipleReader`).
- Todos aceptan `commandTimeout=30` y `CancellationToken` como último parámetro.
- Mapeo fila→objeto: por nombre sin mayúsculas, solo props con `set`; `[ConexionColumn("col")]` renombra. `T` simple (int, string…) lee la última columna no nula.
- Transacción: `await using var tx = await db.BeginTransactionAsync();` mismos métodos Execute*, `await tx.CommitAsync();`. Sin Commit → Rollback automático. `Value==false` NO revierte solo: decidir `RollbackAsync()`.
- `ConexionOdbc`: síncrono, para SQL Server 2008 en Linux; requiere ODBC Driver 18; sin token de cancelación; en texto los `@param` se convierten a `?` posicionales.
- XML a SP: `obj.ToXml()` (atributos camelCase por defecto; `ObjectPropertiesAs.Elements` para elementos) y pasar como `ConexionDbType.Xml`.

## Otros usos frecuentes

```csharp
// Config XML cifrada (C:\Configuration\<App>.xml por defecto)
var cfg = new AppConfiguration();
string? cs = cfg.TryConnectionString("main", true, () => "server=...;");
int t = cfg.TryParameter("Timeout", false, () => new Castable("30")).ToInt32();

// Conversión segura
new Castable("abc").TryInt32(c => 0);

// Log
Log.Write("msg");  ex.Log();     // C:\Logs\<App>\yyyy\MM\...

// AutoMapper
var rb = new ResultBuilder(mapperConfig);
Result<Dto> d = rb.Map<Entidad, Dto>(resultEntidad);
ResultList<Dto> l = rb.MapList<Entidad, Dto>(resultList);
```

Extensiones útiles: `ToDataTable`, `DataTable.ToList<T>`, `ToLetras` (número a letras), `RemoveAccent`, `ToUrlSlug`, `ToXml`, `Clone<T>`, `GetMimeType`. Helpers: `FileHelper` (zip, mime), `DirectoryHelper`, `NetworkHelper`, `ResourceHelper`. `MailSender` es síncrono (`Send`, `SendWithImages` con `cid:img_0`, `SendWithFiles`).

## Advertencias

- `Encrypter` es ofuscación, NO cifrado seguro: no proteger secretos con él.
- `ScreenCapture` solo Windows. AutoMapper 13.0.1 tiene advertencia NU1903 (ver `REVISION.md`).
- Nombres con ortografía del código: `GetPublicExtternalIPAddress`, `ConexionString` (enum), `ToUint32` vs `ToUInt64`.
- En ASP.NET Core fijar `Globals.Instance = new Globals(path)` (ver `src/HotPack.AspNetCoreTest/Program.cs`).

## Al modificar el repo

- Cambios de comportamiento público → actualizar `docs/referencia.md`.
- Agregar prueba en `src/HotPack.Database.Tests` (xUnit; `DbFixture` crea BD temporal `HotPackTests`).
- Release: tag `vAAAA.MM.DD.N` dispara `.github/workflows/release.yml` (DLLs + NuGet).
