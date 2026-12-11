# HotPack

Librería de utilidades para .NET 8: configuración, logging, correo, extensiones y acceso a datos SQL Server con un contrato de respuesta común (`Result`).

- **Referencia de la API:** [`docs/referencia.md`](docs/referencia.md)
- **Hallazgos de la revisión de código:** [`REVISION.md`](REVISION.md)

## Estructura

```
src/
├─ HotPack/                  Núcleo (sin dependencias de BD)
│  ├─ App/                   AppConfiguration (XML + cifrado), Globals
│  ├─ Classes/               Result, Result<T>, ResultList<T>, Castable
│  ├─ Data/                  ConnectionString
│  ├─ DataModel/             ONotifyPropertyChanged
│  ├─ Extensions/            String, IEnumerable, DateTime, Decimal, DataTable, Exception, Object, Xml, Stream, Array, FileInfo, DirectoryInfo
│  ├─ Helpers/               File, Directory, Network, Resource, Expressions
│  └─ Utilities/             Encrypter, Log, MailSender, ScreenCapture, StringCompression
├─ HotPack.Database/         Acceso a datos actual: SqlClient (Conexion) y ODBC (ConexionOdbc)
├─ HotPack.AutoMapper/       ResultBuilder: mapea Result<M> a Result<T>
├─ HotPack.Database.Tests/   Pruebas xUnit (unitarias + integración contra SQL Server LocalDB)
├─ HotPack.Test/             Consola de pruebas manuales (requiere BD)
└─ HotPack.AspNetCoreTest/   Web mínima para probar Globals en ASP.NET Core
```

Solución: `src/HotPack/HotPack.sln`. Salida de compilación: `dist/<Config>/net8.0/`.

```
dotnet build src/HotPack/HotPack.sln
```

`HotPack.Test` lee la cadena de conexión de la variable de entorno `HOTPACK_TEST_CS`.

## Pruebas

```
dotnet test src/HotPack.Database.Tests
```

Las pruebas de integración crean una base temporal `HotPackTests` en `(localdb)\MSSQLLocalDB` (o en el servidor de la variable `HOTPACK_TESTS_SERVER`, con autenticación integrada) y la borran al terminar. Si no hay SQL Server, esas pruebas se **omiten**; las de `ConexionOdbc` además requieren *ODBC Driver 18 for SQL Server*.

## Releases

El workflow `.github/workflows/release.yml` compila en Release, corre las pruebas y publica un GitHub Release con:
- `HotPack-<versión>-dlls.zip`: `HotPack.dll`, `HotPack.Database.dll` y `HotPack.AutoMapper.dll` (con `.pdb`).
- Paquetes NuGet `HotPack`, `HotPack.Database` y `HotPack.AutoMapper` (`.nupkg`), que traen sus dependencias declaradas. Las versiones estables también se publican en [nuget.org](https://www.nuget.org/packages/HotPack) (Trusted Publishing).

```
git tag v2026.12.11.1
git push origin v2026.12.11.1
```

Un push a la rama `main-prod` publica con versión automática `AAAA.M.D.<nº de ejecución>`. También se puede lanzar a mano desde *Actions > Release > Run workflow* indicando la versión. La versión del tag (sin la `v`) se aplica a los ensamblados y paquetes; un tag con sufijo (`v1.2.0-beta1`) se publica como pre-release.

## Ejemplo mínimo

```csharp
using HotPack.Database;

var db = new Conexion(cs);

var p = new ConexionParametersBuilder();
p.AddDefaultOutputParam("pResultado", ConexionDbType.Bit);   // -> Result.Value
p.AddDefaultOutputParam("pMsg", ConexionDbType.VarChar, 300); // -> Result.Message

var prm = p.CreateDefault();
prm.Add("pCodSucursal", ConexionDbType.Int, 9);

var r = await db.ExecuteWithResultsAsync<Articulo>("ProcCatArticulosCon", prm);
if (!r.Value) Console.WriteLine(r.Message);
else foreach (var a in r.Data!) Console.WriteLine(a.Descripcion);

// varias operaciones atómicas
await using var tx = await db.BeginTransactionAsync();
await tx.ExecuteAsync("ProcInsertaEncabezado", p1);
await tx.ExecuteAsync("ProcInsertaDetalle", p2);
await tx.CommitAsync();                 // sin Commit: Rollback automático
```

## Dependencias

SqlClient 5.2.3, System.Data.Odbc 8, AutoMapper 13.0.1 (solo `HotPack.AutoMapper`; con advertencias de seguridad, ver `REVISION.md`), System.Drawing.Common (solo Windows).
