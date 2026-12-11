# HotPack – Referencia

Referencia de la API pública. Resumen y estructura del repo en [`README.md`](../README.md).

## Índice

1. [Resultados: `Result`](#1-resultados-result)
2. [Acceso a datos y transacciones (`HotPack.Database`)](#2-acceso-a-datos-hotpackdatabase)
3. [AutoMapper (`HotPack.AutoMapper`)](#3-automapper-hotpackautomapper)
4. [Configuración y entorno](#4-configuración-y-entorno)
5. [Conversión: `Castable`](#5-conversión-castable)
6. [Extensiones](#6-extensiones)
7. [Helpers](#7-helpers-hotpackhelpers)
8. [Utilidades](#8-utilidades-hotpackutilities)

---

## 1. Resultados: `Result`

Namespace `HotPack.Classes` (`HotPack/Classes/Result.cs`).

| Tipo | Descripción |
|---|---|
| `Result` | `Value` (bool éxito), `Message`, `Code` (int), `Data` (object?), `Bag` (`Dictionary<string, object>`) |
| `Result<T>` | Igual, con `Data` de tipo `T?` |
| `ResultList<T>` | `Result<List<T>>` |
| `ResultBagItem` | Par `Key`/`Value`. Auxiliar: el `Bag` usa un diccionario, no una lista de estos |

**Constructores:** `()`, `(bool value, string msg)`, `(bool value, string msg, data)`, `(Exception ex)` (Value=false, Message=ex.Message). `Result<T>` y `ResultList<T>` además `(Result origin)` (copia Value, Message, Code y Bag).

**Estáticos:** `Result.Create(bool, string[, object])`, `Result.Create(Exception)`; `Result<T>.Create(...)` devuelve `Result<T>`.

**Instancia:**
- `Cast<M>()` / `Cast<M>(M data)`: a `Result<M>` conservando Value, Message, Code y Bag.
- `Map<M>(Func<T?, M>)` (en `Result<T>` y `ResultList<T>`): transforma `Data`, conserva Value, Message, Code y Bag.
- `InfoMessage()` / `InfoMessage(string)`: mensaje informativo interno (solo `Result`).

```csharp
Result<User> Get(int id)
{
    try
    {
        var u = repo.Find(id);
        return u is null ? Result<User>.Create(false, "No existe") : Result<User>.Create(true, "OK", u);
    }
    catch (Exception ex) { return Result<User>.Create(ex); }
}

var dto = Get(1).Map(u => new UserDto { Id = u!.Id });
dto.Bag["origen"] = "api";
```

---

## 2. Acceso a datos (`HotPack.Database`)

Paquetes: Microsoft.Data.SqlClient 5.2.3 y System.Data.Odbc.

### 2.1 Parámetros

`ConexionDbType` (enum): `BigInt, Binary, Bit, Char, Date, DateTime, DateTime2, DateTimeOffset, Decimal, Float, Image, Int, Money, NChar, NText, Numeric, NVarChar, Real, SmallDateTime, SmallInt, SmallMoney, Text, Time, Timestamp, TinyInt, UniqueIdentifier, VarBinary, VarChar, Xml`.

`ConexionParameters` (fluido):

| Método | Descripción |
|---|---|
| `Add(string name, ConexionDbType type, object value)` | Entrada (null → `DBNull`) |
| `Add(name, type, ParameterDirection direction[, int size])` | Con dirección. Size por defecto 300 en VarChar/NVarChar |
| `Add(ConexionParameter p)` | Parámetro ya armado |
| `AddOutput(name, type, string bagAlias = "")` | OUTPUT (size 300 si es VarChar/NVarChar) |
| `AddOutput(name, type, int size, string bagAlias = "")` | OUTPUT con tamaño |
| `AddOutput(name, type, byte precision, byte scale, string bagAlias = "")` | OUTPUT decimal/numeric/money. Sin precisión/escala explícitas un OUTPUT decimal usa (38, 6); antes se truncaba a 0 decimales |
| `Get<T>(name)` | Valor actual (útil tras ejecutar). NULL/`DBNull` → `default(T)`; convierte con `ConexionConversion` |
| `ParameterNames`, `GetParameters()`, `Clear()` | |

`ConexionParametersBuilder`: guarda parámetros por defecto (`AddDefaultParam`, `AddDefaultOutputParam`) y `CreateDefault()` devuelve una **copia nueva** (incluye `BagAlias`).

```csharp
var defaults = new ConexionParametersBuilder();
defaults.AddDefaultOutputParam("pResultado", ConexionDbType.Bit);
defaults.AddDefaultOutputParam("pMsg", ConexionDbType.VarChar, 300);

var p = defaults.CreateDefault();
p.Add("pCodSucursal", ConexionDbType.Int, 9);
p.AddOutput("pTotal", ConexionDbType.Int, "total");   // -> result.Bag["total"]
```

### 2.2 Cómo se llena el `Result`

Tras ejecutar se leen los parámetros **OUTPUT** (los de entrada se ignoran). Primero se busca el nombre exacto (`pResultado`) y, si no hay, uno que lo *contenga*, sin distinguir mayúsculas. Un OUTPUT con `bagAlias` nunca se toma como resultado/mensaje/código, y uno que no se pueda convertir (p. ej. `pCodigoBarras` varchar) se ignora:

| Destino | Nombres |
|---|---|
| `Value` | result, presult, resultado, presultado |
| `Message` | msg, pmsg, message, pmessage, mensaje, pmensaje |
| `Code` | codigo, pcodigo, code, pcode |

- OUTPUT en NULL: `Value=false`; `Message` y `Code` conservan su valor por defecto.
- Sin parámetro de resultado: `Value=true`, `Message="the query has been executed correctly"`.
- Cualquier otro OUTPUT va al `Bag` **solo si** tiene `bagAlias`.

### 2.3 `Conexion` (SqlClient, async)

`new Conexion(connectionString)`; cada llamada abre y cierra su propia conexión. Los métodos Execute* están definidos en `ConexionBase`, que comparten `Conexion` y [`ConexionTransaction`](#27-transacciones). Todos reciben además `commandType = null` (autodetección, ver abajo) y `commandTimeout = 30`.

| Método | Devuelve |
|---|---|
| `ExecuteAsync(query, parameters = null, …)` | `Result` (ExecuteNonQuery) |
| `ExecuteWithResultsAsync(query, parameters, Action<ConexionCastableRow> action, …)` | `Result`; callback por fila |
| `ExecuteWithResultsAsync(query, parameters, DataTable table, …)` | `Result`; llena el `DataTable` |
| `ExecuteWithResultsAsync<T>(query, parameters = null, …)` | `ResultList<T>` |
| `ExecuteToObjectAsync<T>(query, parameters, …)` | `Result<T?>` (primera fila) |
| `ExecuteScalarAsync<T>(query, parameters = null, …)` | `Result<T>` (NULL → `default`; admite `T` anulable) |
| `ExecuteScalarValueAsync<T>(query, parameters = null, …)` | `T` directo. Lanza `ConexionResultException` si el SP reporta `Value == false` |
| `ExecuteWithMultipleResultsAsync(query, parameters, Func<ConexionMultipleReader, Task>, …)` | `Result` |
| `ExecuteWithMultipleResultsAsync<T>(query, parameters, Func<ConexionMultipleReader, Task<T>>, …)` | `Result<T>` |

```csharp
var db = new Conexion(cs);

// lista tipada
var r = await db.ExecuteWithResultsAsync<Articulo>("ProcCatArticulosCon", p);
if (!r.Value) return r.Message;

// fila por fila
await db.ExecuteWithResultsAsync("ProcCatArticulosCon", p, row =>
{
    int cod = row["CodArticulo"].ToInt32();
    string? desc = row["Descripcion"].ToString();
});

// escalar con SQL en texto
var fecha = await db.ExecuteScalarAsync<DateTime>("select getdate()");

// varios recordsets
var multi = await db.ExecuteWithMultipleResultsAsync(
    "SELECT 1 AS CodArticulo; SELECT 2 AS CodArticulo", null,
    async rd =>
    {
        var uno = await rd.ResultsToObjectAsync<Articulo>();   // 1er recordset, 1a fila
        var lista = await rd.ResultsAsync<Articulo>();         // 2o recordset
    },
    commandType: CommandType.Text);   // opcional: se detecta solo
```

**Stored procedure o texto SQL (sin indicar `CommandType`):** todos los `Execute*` aceptan ambos. Si `commandType` es `null`:
- un nombre solo (`ProcCat`, `dbo.ProcCat`, `[dbo].[Proc Cat]`, hasta `srv.db.esquema.objeto`) → **stored procedure**;
- cualquier otra cosa (`select …`, `insert …`, `update …`, `exec sp @a = 1`, `with …`) → **texto SQL**.

Pasar `CommandType.StoredProcedure` o `.Text` explícito siempre manda. En texto, los parámetros se escriben como `@nombre` en la consulta y se agregan con o sin `@` (`Add("id", …)`). `ExecuteAsync` deja en `Result.Data` las **filas afectadas** (`int`) de un INSERT/UPDATE/DELETE.

```csharp
var lista = await db.ExecuteWithResultsAsync<Articulo>("select * from Articulos where Activo = @a", new ConexionParameters().Add("a", ConexionDbType.Bit, true));
var r = await db.ExecuteAsync("update Articulos set Activo = 0 where Id = @id", new ConexionParameters().Add("id", ConexionDbType.Int, 5));
int filas = (int)r.Data!;
```

**Escalar directo:** `ExecuteScalarValueAsync<T>` (y `ConexionOdbc.ExecuteScalarValue<T>`) devuelve el valor sin pasar por `Result`. Si el SP reporta fallo (`pResultado` en false, incluido OUTPUT en NULL) lanza `ConexionResultException`, con `Message` (el `pMsg` del SP), `Code` y `Bag`. Un escalar NULL da `default(T)`: use `int?` para distinguirlo de 0.

```csharp
int total = await db.ExecuteScalarValueAsync<int>("select count(*) from T");

try { int id = await db.ExecuteScalarValueAsync<int>("ProcNuevoFolio", p); }
catch (ConexionResultException ex) { Console.WriteLine($"{ex.Code}: {ex.Message}"); }
```

**Cancelación:** todos los métodos async reciben un `CancellationToken cancellationToken = default` como **último** parámetro (tras `commandTimeout`; con parámetros nombrados: `cancellationToken: ct`). También `BeginTransactionAsync`, `CommitAsync` y `RollbackAsync`.
- Al cancelar se cancela el comando **en el servidor** (incluso durante la lectura de filas) y se lanza `OperationCanceledException`, nunca una `SqlException`.
- Un token ya cancelado lanza antes de abrir la conexión.
- Dentro de una transacción, cancelar un comando **no** termina la transacción: lo ejecutado antes sigue pendiente; decida `RollbackAsync()` o continuar. Cancelar mientras espera turno (otra llamada usa la conexión) también lanza.
- `ConexionOdbc` es síncrono y no admite token.

```csharp
using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
try { var r = await db.ExecuteWithResultsAsync<Articulo>("ProcPesado", p, cancellationToken: cts.Token); }
catch (OperationCanceledException) { /* se canceló o venció el plazo */ }
```

### 2.4 Mapeo fila → objeto

- Columna ↔ campo o propiedad por nombre (sin distinguir mayúsculas). `[ConexionColumn("col")]` (propiedades **y** campos) cambia el nombre.
- Solo propiedades con `set`. Columnas `NULL` se omiten.
- `ConexionConversion.Convertir` adapta el tipo: INT→decimal, BIT→int, `int?`, enums (desde número **o texto**, p. ej. `'Activo'`), Guid, string, `DateOnly`, `TimeOnly`, `DateTimeOffset`…
- `T` puede ser clase (con constructor sin parámetros) o `struct`.
- Si falla lanza `Falló al serializar la columna '<col>'`.
- Si `T` es un tipo simple (primitivo, `string`, `decimal`, `DateTime`, `DateTimeOffset`, `TimeSpan`, `Guid`, `byte[]`, enum o nullable de ellos) se lee la última columna no nula de cada fila: `ExecuteWithResultsAsync<int>("select Id from …")`.

```csharp
public class ProductoEntity
{
    [ConexionColumn("producto_id")] public int Id { get; set; }
    [ConexionColumn("nombre_producto")] public string? Nombre { get; set; }
    public int Stock { get; set; }           // columna "Stock"
}
```

### 2.5 `ConexionCastableRow` y `ConexionMultipleReader`

- `ConexionCastableRow`: indexador por nombre o posición (`row["Col"]`, `row[0]`) o `Column(...)`; devuelve [`Castable`](#5-conversión-castable).
- `ConexionMultipleReader`:
  - `ResultsAsync<T>()` lee el recordset actual como `List<T>` y avanza al siguiente.
  - `ResultsToObjectAsync<T>()` devuelve la primera fila de ese recordset.
  - Si no quedan recordsets lanza `No hay mas recordsets que leer`.

### 2.6 `ConexionOdbc` (síncrono)

Alternativa para SQL Server 2008 en Linux (evita el bug de TLS de SqlClient). Requiere **ODBC Driver 18 for SQL Server**.

- Recibe una cadena en formato SqlClient y la convierte: `Encrypt=no;TrustServerCertificate=yes`, usuario/clave escapados, soporta `Integrated Security`.
- Stored procedures (`{CALL sp(?,?)}`) **o texto SQL**, con la misma autodetección que `Conexion` y un `CommandType? commandType = null` opcional al final de cada método. Timeout en la propiedad `ConexionTimeOut` (30 s).
- En texto, ODBC es posicional: se escribe `@nombre` en la consulta y `ConexionOdbc` lo convierte a `?` en el orden en que aparece (un parámetro repetido se enlaza varias veces; `@x` dentro de literales `'…'` y comentarios no se toca). Los parámetros OUTPUT solo se admiten en stored procedures (en texto lanza `NotSupportedException`).
- Métodos (mismo contrato `Result`): `Execute`, `ExecuteWithResults<T>`, `ExecuteWithResults(sp, p, Action<ConexionCastableRow>)`, `ExecuteToObject<T>`, `ExecuteScalar` (devuelve `Castable`), `ExecuteScalar<T>`, `RecordsetsExecute` + `RecordsetsResults<T>()` (saca un recordset por llamada).
- Los errores de conversión lanzan excepción, igual que `Conexion`.
- `datetime2` y `datetimeoffset` viajan como texto ISO (7 decimales, con offset) para no perder precisión. Los OUTPUT de esos tipos llegan al `Bag` como texto; `Get<DateTime>` / el mapeo los convierten.
- `System.Data.Odbc` no entiende algunos tipos de SQL Server (p. ej. `time`): esas columnas se leen como texto y se convierten al tipo de la propiedad.
- `RecordsetsResults<T>` guarda estado en la instancia: no es seguro para varios hilos.

### 2.7 Transacciones

`Conexion.BeginTransactionAsync(IsolationLevel = ReadCommitted)` devuelve un `ConexionTransaction`: una conexión y una transacción compartidas, con **los mismos métodos Execute\*** que `Conexion` y el mismo contrato `Result`.

| Miembro | Descripción |
|---|---|
| `CommitAsync()` / `RollbackAsync()` | Terminan la transacción. Llamar a cualquiera dos veces, o ejecutar algo después, lanza `InvalidOperationException` |
| `DisposeAsync()` (`await using`) | Si no hubo Commit, hace **Rollback** |
| `IsCompleted`, `IsolationLevel` | Estado |

- Las llamadas concurrentes sobre la misma transacción se serializan (una conexión no admite comandos en paralelo).
- Una excepción SQL **no** hace rollback sola: si se sale del `await using` sin `CommitAsync`, se revierte todo.
- `Result.Value == false` (convención `pResultado`) tampoco revierte: decida en su código si hace `RollbackAsync()` o continúa.
- Un SP que abra su propio `BEGIN TRAN` funciona (transacciones anidadas de SQL Server).

```csharp
await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted);

var enc = await tx.ExecuteAsync("ProcInsertaEncabezado", p1);
if (!enc.Value) return enc;                       // sale sin Commit: Rollback automático

foreach (var linea in lineas)
    await tx.ExecuteAsync("ProcInsertaDetalle", ParametrosDe(linea));

await tx.CommitAsync();
```

`ConexionOdbc.BeginTransaction(IsolationLevel)` devuelve un `ConexionOdbcTransaction` con el mismo patrón, síncrono: `Commit()`, `Rollback()`, `Dispose()` (Rollback si no hubo Commit) y los métodos de `ConexionOdbc`.

---

## 3. AutoMapper (`HotPack.AutoMapper`)

```csharp
var rb = new ResultBuilder(mapperConfig);            // IConfigurationProvider | IMapper | Profile
Result<Dto>     r1 = rb.Map<Entidad, Dto>(resultEntidad);
ResultList<Dto> r2 = rb.MapList<Entidad, Dto>(resultListEntidad);
```

Copia Value, Message, Code y Bag, y mapea `Data`. Usa AutoMapper 13.0.1, que tiene advertencias de seguridad (NU1903); los parches están en versiones con licencia comercial.

---

## 4. Configuración y entorno

### `AppConfiguration` (`HotPack.App`)

Archivo XML con `<Parametros>` y `<Conexiones>`; los valores pueden ir cifrados con [`Encrypter`](#encrypter). Ruta por defecto: `C:\Configuration\<AppName>.xml`. Si el archivo no existe se crea.

| Miembro | Descripción |
|---|---|
| Constructores `()`, `(path)`, `(path, Encrypter)`, `(Encrypter)` | Sin `Encrypter` usa una llave por defecto interna |
| `Path` | Ruta del archivo |
| `Create(type, name, value, encrypt, comment = null)` | Agrega un parámetro o cadena de conexión |
| `Update(type, name, value, encrypt, comment = null)` | Modifica (cifra si `encrypt`); lanza si no existe |
| `ListAll(type, decrypt = false)` | `List<AppConfigurationItemModel>` |
| `TryParameter(name, decrypt, Func<Castable?> onError, comment = null)` | Lee un parámetro; si no existe, lo crea con el valor de `onError` |
| `ConnectionString(name)` | Valor tal cual está guardado |
| `ConnectionString(name, decrypt)` | Opcionalmente descifrado |
| `ConnectionString(name, decrypt, createIfNotExists, defaultValue)` | Si no existe y `createIfNotExists`, la crea (cifrada si `decrypt`) con `defaultValue` o una por defecto |
| `TryConnectionString(name, decrypt, Func<string> onError, comment = null)` | Como `TryParameter` para cadenas de conexión |

`AppConfigurationType`: `Parameter`, `ConexionString`. `AppConfigurationItemModel`: `Type`, `Name`, `Value` (`Castable?`); constructores `()` y `(type, name, string value)`.

```csharp
var cfg = new AppConfiguration(@"C:\MiApp\config.xml", new Encrypter("MiLlave"));
cfg.Create(AppConfigurationType.ConexionString, "main", cs, encrypt: true);
string? cs2 = cfg.ConnectionString("main", decrypt: true);
int timeout = cfg.TryParameter("Timeout", false, () => new Castable("30")).ToInt32();
```

### `Globals`

`Globals.Instance` (estático, reasignable): `ApplicationPath`, `ApplicationName`, `ApplicationVersion` (del ensamblado de entrada). `new Globals(path)` fija la ruta base (en ASP.NET Core: `Globals.Instance = new Globals(env.ContentRootPath)`). Estáticos: `IsAspNetCoreApp()`, `IsDesktopApp()`, `IsConsoleApp()`.

### `ConnectionString` (`HotPack.Data`)

Clase `sealed`: `Server`, `Database`, `User`, `Password`; constructores `()` y `(server, database, user, password)`; `ToMsqlConnectionString()` devuelve `"data source = …; initial catalog = …; user id = …; password = …"`.

### `ONotifyPropertyChanged<T>` (`HotPack.DataModel`)

Clase base abstracta de `INotifyPropertyChanged`. Métodos `protected virtual`: `OnPropertyChanged(string)` y `OnPropertyChanged(Expression<Func<T, object>>)`.

```csharp
public class PersonaVM : ONotifyPropertyChanged<PersonaVM>
{
    private int _edad;
    public int Edad { get => _edad; set { _edad = value; OnPropertyChanged(p => p.Edad); } }
}
```

---

## 5. Conversión: `Castable`

`HotPack.Classes.Castable` envuelve un valor (`new Castable(obj)`).

- `ToXxx()` lanza excepción si no puede convertir; `TryXxx(Func<Castable, T> onError)` devuelve lo que retorne el callback (solo si no se pudo convertir).
- Los enteros aceptan también un decimal sin parte fraccionaria (`"5.00"` → 5). `ToDateTime` conserva la fracción de segundo de un `DateTime`; `ToBoolean` acepta `true/false` y `1/0`.
- Tipos: `Int32`, `Uint32`, `Decimal`, `Single`, `Double`, `Int64`, `UInt64`, `Boolean`, `Byte`, `Bytes`, `DateTime`, más `ToString()` y `TryString`. (Ojo con la capitalización: `ToUint32`/`TryUint32` pero `ToUInt64`/`TryUInt64`.)
- La conversión usa la cultura actual del sistema.

```csharp
new Castable("123").ToInt32();                 // 123
new Castable("abc").TryInt32(c => 0);          // 0
new Castable("2023-12-01").ToDateTime();
```

---

## 6. Extensiones

| Clase | Métodos |
|---|---|
| `StringExtensions` | `ToCamelCase()` (primera en minúscula y sin `_`), `ForEach(Action<char>)`, `CountChar(char)`, `IsNumeric()`, `Contains(params string[])` (true si contiene **alguno**), `RemoveIlegalCharactersXML()`, `ToUTF8Encoding()`, `IsNullOrWhiteSpace()`, `RemoveAccent()`. `ToUrlSlug(value)` es un **método estático normal**: `StringExtensions.ToUrlSlug(titulo)` |
| `IEnumerableExtensions` | `ToObservableCollection()`, `ToDataTable(tableName = "")`, `ToDataTable(tableName, params Expression<Func<T, object>>[] includeOnly)` |
| `DataTableExtensions` | `List<T>.ToDataTable()`, `DataTable.ToList<T>()`, `DataRow.GetItem<T>()`, `DataTable.ToJson()` |
| `DateTimeExtensions` | `Default()` devuelve `1900-01-01` |
| `DecimalExtensions` | `decimal.ToLetras(bool asMoney = false)`, `long.ToLetras()` (número a letras) |
| `ObjectExtensions` | `SerializeToXml()`, `Clone<T>()`, `ToXml()` con sobrecargas `(ObjectPropertiesAs)`, `(string rootName)` o ambas (ver abajo) |
| `ExceptionExtensions` | `ex.Log()`, `ex.Log(saveDirectory)`, `ex.Log(saveDirectory, extras)`: escribe con [`Log`](#log) |
| `StreamExtensions` | `CopyTo(Stream)`, `ToArray()` |
| `XmlDocumentExtensions` | `Indent()` (XML formateado como string) |
| `ArrayExtensions` | `T[].ForEach`, `T[].Map`, `List<T>.Map` |
| `FileInfoExtensions` | `GetMimeType()` |
| `DirectoryInfoExtensions` | `GetDirectoryPaths()`, `GetDirectoryNames()` |

**`ToXml()`** (`ObjectPropertiesAs.Attributes` por defecto, o `Elements`):

- Propiedades públicas de instancia legibles, sin indexadores ni `[XmlIgnore]`. Atributos en camelCase (`Nombre` → `nombre`); en modo `Elements` el nombre original.
- **Nulos:** una propiedad simple `null` se omite (en un SP, `value()` da NULL); un objeto o lista `null` sale como elemento vacío.
- **Objetos anidados:** el elemento lleva el **nombre de la propiedad** (`Casa`, `Trabajo`) y respeta el modo (en `Elements` también salen como elementos).
- **Colecciones** (arreglos, `List`, `IList<T>`, `ObservableCollection`, `HashSet`…): elemento con el nombre de la propiedad y un hijo por item, con el nombre del tipo del item (`<Lineas><Linea …/></Lineas>`). Los items `null` se omiten.
- **Diccionarios:** `<D><Item key="k" value="1" /></D>` (si el valor no es simple, va como elemento hijo).
- **`byte[]` / `List<byte>`:** base64 (`base64String`).
- **Valores simples** (incluidos `enum`, `Guid`, `DateTimeOffset`, `TimeSpan`, `DateOnly`, `TimeOnly`) en la raíz: `<Int32 value="5" />`. Fechas `DateTime`/`DateTime?` con el formato `yyyyMMdd HH:mm:ss` (cultura invariante); los caracteres de control inválidos en XML se descartan.
- Una **referencia circular** (o más de 64 niveles) lanza excepción (`InnerException` = `InvalidOperationException`).
- La raíz de una lista se llama `List` (antes `List_x0060_1`); la de un arreglo, `ArrayOf<Tipo>`.

```csharp
"Café con leche".RemoveAccent();                      // "Cafe con leche"
StringExtensions.ToUrlSlug("Mi Artículo Nuevo");      // "mi-articulo-nuevo"
"error crítico".Contains("error", "otro");            // true
var tabla = productos.ToDataTable("Productos", p => p.Nombre, p => p.Precio);
```

---

## 7. Helpers (`HotPack.Helpers`)

| Clase | Métodos |
|---|---|
| `ExpressionsHelper` | `GetPropertyName<T>(Expression<Func<T, object>>)`: nombre de la propiedad |
| `FileHelper` | `GetMimeTypeByExtension(".pdf")`, `GetMimeTypeByFile(path)` (≈560 extensiones; por defecto `application/octet-stream`), `Zip`, `UnZip`, `ZipDirectory`, `UnZipDirectory`; con `FileArchiver` (`_7Zip`, `Rar`, `Zip`) usa un compresor externo |
| `DirectoryHelper` | `CreateDirectories(fullPath)`, `Copy(source, dest, …)` (con `overwrite`, `deleteSource`, callback por archivo), `Move(source, dest[, callback])` |
| `NetworkHelper` | `GetLocalIPAddress()`, `GetLocalIPAdresses()`, `GetPublicExtternalIPAddress()` (nombre con la ortografía del código) |
| `ResourceHelper` | `GetEmbeddedResource(name[, assembly])` (string), `GetEmbeddedResourceAsBytes(name[, assembly])` |

---

## 8. Utilidades (`HotPack.Utilities`)

### `Encrypter`

`new Encrypter(userKey)`; `Encrypt(string?)`, `Decrypt(string?)` y el estático `EncryptString(key, text, Mode)`.

> Es una **ofuscación** simétrica tipo Vigenère (sobre `Microsoft.VisualBasic.Strings`), **no cifrado seguro**: no usar para proteger secretos. No usa el último carácter de la llave (cambiarlo invalidaría lo ya cifrado). Llave vacía lanza `ArgumentException`.

### `Log`

- `Log.Write(msg)` / `Log.Write(msg, directory)`; instancia: `new Log(path).WriteLog(msg)`.
- Archivo por defecto `C:\Logs\<App>\yyyy\MM\[yyyy-MM-dd] <App>.log`; crea las carpetas.
- Cada línea: `[ yyyy-MM-dd hh:mm:ss tt ] mensaje`. Agrega al final del archivo; seguro entre hilos y procesos.
- `ex.Log()` escribe módulo, clase, método, mensaje y stack trace.

### `MailSender`

`new MailSender(smtpServer, port, enableSSL, user, password)`; síncrono.

- `Send(from, to, subject, content, isBodyHtml)`
- `SendWithImages(from, to, subject, content, Image[] images, MailSenderAttachmentList? files = null)`: las imágenes se referencian como `cid:img_0`, `cid:img_1`…
- `SendWithFiles(...)` acepta `FileStream[]` (cierra los streams al terminar), `params MailSenderAttachment[]` o un `MailSenderAttachmentList`.

`MailSenderAttachment(path | name + byte[] | name + Stream [, mimeType])`; `MailSenderAttachmentList` es un `IList<MailSenderAttachment>` con `Add(path | name + bytes | name + stream [, mimeType])`; `MailSenderAttachmentImage(source)`.

### Otras

- `StringCompression.Compress(string)` / `Decompress(string)`.
- `ScreenCapture` (solo Windows, System.Drawing): `CaptureScreen()`, `CaptureWindow(handle)`, `CaptureScreenToFile(file, format)`, `CaptureWindowToFile(handle, file, format)`.
