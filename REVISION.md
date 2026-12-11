# Revisión de código

## Estado de correcciones

Corregidos: #1 (credencial fuera del código; **falta rotar el password**), #3–#7, #9–#16, #18–#20, `ServicePointManager`, duplicación de `Conexion` (ahora `RunAsync` + `ConexionMapper`), `Encrypter` con llave vacía y chars no ASCII.
Pendientes por decisión: #2 AutoMapper (14.x sigue vulnerable; los parches están en 15+, con licencia comercial), #8 (alias vacío en Bag es por diseño), #17 último char de la llave (cambiarlo rompe datos ya cifrados), `HotPack.Dapper` (no se tocó salvo ctor), MailSender, preview de System.Drawing.Common.
Cambio de comportamiento: `Log` ahora agrega al final del archivo (antes insertaba arriba).

Compila sin errores (17 advertencias). Hallazgos por severidad, verificados leyendo el código (no se ejecutó contra BD).

## Segunda pasada: métodos de conexión (probada contra SQL Server LocalDB, SqlClient y ODBC)

Corregido: OUTPUT decimal truncado a 0 decimales; `pCodigoBarras` (varchar) tomado como `Code` y lanzando; mapeo con `struct`, enum desde texto, `DateOnly`/`TimeOnly`/`DateTimeOffset`; parámetro de entrada sin valor ("expects parameter … not supplied"); ODBC con columnas `time`; mapeo de campos estáticos/const; `ExecuteToObject` leía todas las filas; mensaje de columna mal atribuido; en `Castable`: `ToDateTime` no lanzaba y perdía la fracción de segundo, `TryBoolean` llamaba `onError` cuando sí parseaba, enteros desde `decimal` ("5.00") fallaban.
Resuelto después: se eliminó `HotPack.Dapper`; ODBC ya no pierde precisión en `datetime2`/`datetimeoffset`; hay pruebas en `src/HotPack.Database.Tests`.
Transacciones: `Conexion.BeginTransactionAsync` y `ConexionOdbc.BeginTransaction` (con `IsolationLevel`), probadas.
`CancellationToken` en todos los métodos async de `Conexion`/`ConexionTransaction` (cancela en el servidor y lanza `OperationCanceledException`), probado.
`ExecuteScalarValueAsync<T>` / `ExecuteScalarValue<T>` (valor directo; lanza `ConexionResultException` si Value es false), probado.
Todos los `Execute*` aceptan SP y texto SQL sin indicar `CommandType` (autodetección) en `Conexion`, `ConexionTransaction`, `ConexionOdbc` y `ConexionOdbcTransaction`; `ExecuteAsync` informa filas afectadas en `Result.Data`. Probado.
Pendiente: nada de este bloque.

## `ToXml()` (probado)

Corregido: **StackOverflow** con cualquier arreglo (`byte[]`, `int[]`…) o referencia circular (ahora lanza `InvalidOperationException`); `List<byte>` (InvalidCastException); `Dictionary`/`ObservableCollection`/`HashSet` (excepción o basura); `IList<T>` (salía como `System.Collections.Generic.List`1[...]`); propiedad `null` en modo `Elements` (ArgumentNullException); indexadores y propiedades solo escritura; caracteres de control; `DateTime?` con otro formato; fechas dependientes de la cultura; `enum`/`Guid`/`DateTimeOffset` en la raíz (salían sin datos); nulos dentro de listas; objetos anidados siempre con atributos y con el nombre del *tipo* (dos propiedades del mismo tipo eran indistinguibles; ahora nombre de propiedad y mismo modo); raíz `List_x0060_1`.
Cambio de comportamiento a revisar en consumidores del XML: nodos anidados con nombre de propiedad en lugar del de tipo, y anidados en modo `Elements`.
Pendiente aparte: `StringExtensions.RemoveIlegalCharactersXML` no solo "quita ilegales": elimina todo carácter que no sea letra, dígito o espacio (acentos incluidos); su nombre engaña.

## Crítico

1. **Credenciales reales en el repo (el repo es público)** — `src/HotPack.Test/Program.cs` tenía una cadena de conexión con servidor interno, usuario `sa` y su password. Ya se quitó del código (ahora `HOTPACK_TEST_CS`), pero estuvo en el historial público de git desde el 2024-09-08 (el historial se reinició el 2026-12-11 con un solo commit, pero cualquiera pudo haberlo copiado): hay que **rotar ese password ya** y revisar quién tuvo acceso al servidor; reiniciar el historial no deshace la exposición.
2. **AutoMapper 13.0.1** tiene 3 vulnerabilidades altas (NU1903). Actualizar a la última versión.

## Bugs

| # | Archivo | Problema |
|---|---|---|
| 3 | `Database/Conexion.cs` `GetResult*` | `parameters.Get<bool/string/int>` usa `Convert.ChangeType`; si el SP deja un OUTPUT en NULL (`DBNull`) lanza `InvalidCastException`. `ConexionOdbc` lo evita con `TryGet`; `Conexion` no. |
| 4 | `Conexion.cs` `GetResult*` | Detección por *contiene*: un parámetro de entrada como `pCodigoCliente` o `pResultadoAnterior` se toma como `Code`/`Value` (y puede lanzar al convertir). `AddToBag` usa igualdad exacta → criterios inconsistentes. |
| 5 | `Conexion.cs:91` `GetResultList` | No copia `Code` (se pierde en `ExecuteWithResultsAsync<T>`). `ConexionOdbc` sí. |
| 6 | `Conexion.cs:679`, `ConexionOdbc.cs:224` | `Convert.ChangeType(scalar, typeof(T))`: NRE/InvalidCast si el escalar es null/DBNull (Conexion) y falla con `T` anulable (`int?`, `DateTime?`). |
| 7 | `ConexionParametersBuilder.CreateDefault` | No copia `BagAlias`: los outputs por defecto pierden su alias. |
| 8 | `Conexion.cs` AddToBag | Output sin `BagAlias` se ignora en silencio; `param.BagAlias ?? param.Name` nunca usa `Name`. |
| 9 | `Conexion.cs` `ResultsInDataReader` (y `ConexionMultipleReader`) | Lista de "primitivos" omite `DateTime`, `Guid`, `byte`, `byte[]`, nullables: `T=DateTime` crea instancia y no mapea nada (devuelve `default`). |
| 10 | `ConexionOdbc.MapRows` | `catch { }` traga errores de conversión → propiedades quedan en default sin aviso (distinto a `Conexion`, que lanza). `RecordsetsResults` ignora `[ConexionColumn]`, y los `Nullable` nunca se asignan (`Convert.ChangeType` falla y se traga). |
| 11 | `ConexionOdbc.ExecuteScalar` | `catch { return DBNull }` oculta cualquier error (conexión, SP inexistente). |
| 12 | `ConexionOdbc.ToOdbcCs` | Concatena password sin escapar (`;`, `}` rompen la cadena o inyectan opciones); fuerza `Encrypt=no` y `TrustServerCertificate=yes` ignorando lo que traiga la cadena; no soporta `Integrated Security`. Solo SP (`{CALL}`): no admite texto SQL como `Conexion`. |
| 13 | `AppConfiguration.cs:132` | `if (createIfNotExists is not null)` siempre es true (el default es `false`, no null) → `Parameter()` **crea** el parámetro aunque se pidió no crearlo. |
| 14 | `AppConfiguration.cs:339` `Update` | Ignora `encrypt`: guarda el valor en claro aunque se pida cifrar. Para cadenas de conexión similar. |
| 15 | `AppConfiguration.cs:344-350` | `(XmlComment?)nod.PreviousSibling` lanza `InvalidCastException` si el hermano previo es un elemento; `_xml.InsertBefore(..., nod)` falla porque `nod` no es hijo del documento (debe ser del nodo `Parametros`). |
| 16 | `AppConfiguration.ConnectionString(name, decrypt, create, default)` | Al crear con `defaultValue` lo guarda en claro, pero si `decrypt=true` luego lo "descifra" → basura. Con `defaultValue` vacío devuelve `""` aunque guardó el default. |
| 17 | `Encrypter.cs:85,102` | `j = (j+1) >= n ? 1 : j+1` nunca usa el último carácter de la llave. Llave vacía → `IndexOutOfRange`. Texto con chars >255 → `Chr` lanza. `Strings.Chr` depende del codepage del sistema (resultado distinto entre equipos/Linux). Cambiarlo rompe datos ya cifrados: documentarlo o versionar. |
| 18 | `Result.cs` `Map<M>` (Result<T> y ResultList<T>) | No copia `Bag`. |
| 19 | `Result<T>.Create(...)` estático | Devuelve `Result` no genérico (pierde el tipo). |
| 20 | `Log.cs:56-93` | Cada escritura lee todo el archivo y lo reescribe con la entrada nueva arriba: O(tamaño) por línea, sin lock → con hilos/procesos concurrentes se pierden entradas o lanza `IOException`. Ruta por defecto `C:\Logs` (solo Windows). |

## Riesgos de diseño / mantenimiento

- `Conexion`: la preparación del comando y la sincronización de outputs están copiadas 8 veces (y `GetResult`/`GetResult<T>`/`AddToBag` ×3). Extraer `CreateCommand(...)` y `SyncOutputs(...)` quitaría ~250 líneas y evita que un fix se aplique en un lado y no en otro (ya pasó: #5).
- `Conexion` constructor: `ServicePointManager.SecurityProtocol = Tls11 | Tls12` modifica estado **global** del proceso, está obsoleto y no afecta a SqlClient; además habilita TLS 1.1. Quitar.
- Los `DataReader` no se disponen explícitamente (se cierran al cerrar la conexión por el `using`); en `ExecuteWithResultsAsync` con callback, si `action` lanza se pierde el sincronizado de outputs (normal, pero sin `try/finally`).
- Mapeo por reflexión recorre todas las propiedades por columna y por fila: cachear `PropertyInfo` por tipo si hay volúmenes grandes.
- `ConexionMultipleReader` envuelve lecturas síncronas en `Task.Run` (cambio de hilo sin beneficio); `ConexionOdbc._resultsets` es estado de instancia no seguro para hilos.
- `HotPack.Dapper` duplica `Conexion*` de `HotPack.Database` y usa `SqlClient 6.0.0-preview` vs `5.2.3` en Database; `System.Drawing.Common 9.0.0-rc.2` (preview) en el núcleo y solo funciona en Windows (CA1416 ×6). Decidir si Dapper sigue vivo; si no, eliminarlo.
- `MailSender`: `SmtpClient` está obsoleto (usar MailKit), no se dispone `_client`, `SendWithFiles(FileStream[])` cierra los streams del llamador al disponer el `MailMessage`.
- Versiones inconsistentes entre csproj (`2024.10.17.1` vs `2026.10.7.1` en Database).
- `NetworkHelper` usa `WebClient` (obsoleto, SYSLIB0014).
- Código muerto/ruido: `using static ...JavaScript.JSType` en `Result.cs` y `Dapper/Conexion.cs`, bloques comentados en `ExceptionExtensions` y `ConexionParameters`, `int x = 0` en `HotPack.Test`.
- Sin pruebas automatizadas: `HotPack.Test` es un script manual contra una BD real. Candidatos más rentables para xUnit (no necesitan BD): `ConexionConversion`, `Encrypter` (round-trip), `Result.Map/Cast`, `ConexionParameters.Get`, `AppConfiguration` (archivo temporal).

## Orden sugerido de arreglo

1. #1 y #2 (seguridad).
2. #13, #14, #15, #16 (`AppConfiguration`: pérdida/corrupción de config).
3. #3, #4, #5, #6 (`Conexion`: excepciones inesperadas / datos perdidos); aprovechar para deduplicar.
4. #20 (Log) y #10–#12 (ODBC).
5. Resto.
