using HotPack.Classes;
using Microsoft.Data.SqlClient;
using System.Collections;
using System.Data;
using System.Data.Odbc;
using System.Globalization;
using System.Reflection;

namespace HotPack.Database
{
    /// <summary>
    /// Métodos de ejecución (síncronos) compartidos por <see cref="ConexionOdbc"/> (una conexión por llamada) y
    /// <see cref="ConexionOdbcTransaction"/> (una conexión y transacción compartidas). Stored procedures o texto SQL.
    /// </summary>
    public abstract class ConexionOdbcBase
    {
        private Queue<object> _resultsets = new();

        public int ConexionTimeOut { get; set; } = 30;

        // Arma el comando, ejecuta `body` y sincroniza los OUTPUT. `body` debe cerrar su reader antes de volver.
        protected abstract T Run<T>(string sp, ConexionParameters? p, CommandType? commandType, Func<OdbcCommand, T> body);

        protected T RunOn<T>(OdbcConnection conn, OdbcTransaction? tx, string sp, ConexionParameters? p, CommandType? commandType, Func<OdbcCommand, T> body)
        {
            using var cmd = BuildCmd(conn, tx, sp, p, commandType, out var bound);
            var value = body(cmd);
            SyncOutputs(cmd, bound);
            return value;
        }

        // --- helpers privados ---

        private static OdbcType ToOdbcType(DbType t) => t switch
        {
            DbType.String or DbType.AnsiString                       => OdbcType.NVarChar,
            DbType.StringFixedLength or DbType.AnsiStringFixedLength => OdbcType.NChar,
            DbType.Int32                                             => OdbcType.Int,
            DbType.Int16                                             => OdbcType.SmallInt,
            DbType.Int64                                             => OdbcType.BigInt,
            DbType.Boolean                                           => OdbcType.Bit,
            DbType.Byte                                              => OdbcType.TinyInt,
            DbType.Decimal or DbType.Currency                        => OdbcType.Decimal,
            DbType.Double                                            => OdbcType.Double,
            DbType.Single                                            => OdbcType.Real,
            DbType.DateTime                                          => OdbcType.DateTime,
            // OdbcType no tiene datetime2/datetimeoffset: viajan como texto ISO (7 decimales / offset) para no perder precisión
            DbType.DateTime2 or DbType.DateTimeOffset                => OdbcType.NVarChar,
            DbType.Date                                              => OdbcType.Date,
            DbType.Time                                              => OdbcType.Time,
            DbType.Binary                                            => OdbcType.Binary,
            DbType.Guid                                              => OdbcType.UniqueIdentifier,
            _                                                        => OdbcType.NVarChar,
        };

        private static object ToOdbcValue(ConexionParameter cp) => cp.Value switch
        {
            null => DBNull.Value,
            DateTime d when cp.Type == DbType.DateTime2 => d.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture),
            DateTimeOffset o when cp.Type == DbType.DateTimeOffset => o.ToString("yyyy-MM-dd HH:mm:ss.fffffff zzz", CultureInfo.InvariantCulture),
            DateTime d when cp.Type == DbType.DateTimeOffset => new DateTimeOffset(d).ToString("yyyy-MM-dd HH:mm:ss.fffffff zzz", CultureInfo.InvariantCulture),
            var v => v,
        };

        // Reemplaza @nombre por ? (ODBC es posicional) respetando literales 'texto' y comentarios; devuelve los
        // parámetros en el orden en que aparecen (uno repetido se enlaza varias veces).
        private static string BindNamed(string sql, List<ConexionParameter> declared, List<ConexionParameter> ordered)
        {
            var sb = new System.Text.StringBuilder(sql.Length);
            for (int i = 0; i < sql.Length; i++)
            {
                char c = sql[i];

                if (c == '\'')                                   // literal: se copia tal cual ('' escapa la comilla)
                {
                    int j = i + 1;
                    while (j < sql.Length && !(sql[j] == '\'' && (j + 1 >= sql.Length || sql[j + 1] != '\''))) j += sql[j] == '\'' ? 2 : 1;
                    j = Math.Min(j, sql.Length - 1);
                    sb.Append(sql, i, j - i + 1); i = j; continue;
                }
                if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-')   // comentario de línea
                {
                    int j = sql.IndexOf('\n', i); if (j < 0) j = sql.Length - 1;
                    sb.Append(sql, i, j - i + 1); i = j; continue;
                }
                if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')   // comentario de bloque
                {
                    int j = sql.IndexOf("*/", i + 2, StringComparison.Ordinal); j = j < 0 ? sql.Length - 1 : j + 1;
                    sb.Append(sql, i, j - i + 1); i = j; continue;
                }
                if (c == '@' && i + 1 < sql.Length && (char.IsLetterOrDigit(sql[i + 1]) || sql[i + 1] == '_'))
                {
                    int j = i + 1;
                    while (j < sql.Length && (char.IsLetterOrDigit(sql[j]) || sql[j] == '_')) j++;
                    var name = sql.Substring(i + 1, j - i - 1);
                    var p = declared.FirstOrDefault(x => string.Equals(x.Name.TrimStart('@'), name, StringComparison.OrdinalIgnoreCase));
                    if (p != null) { sb.Append('?'); ordered.Add(p); i = j - 1; continue; }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        private OdbcCommand BuildCmd(OdbcConnection conn, OdbcTransaction? tx, string sp, ConexionParameters? p, CommandType? commandType, out List<ConexionParameter> bound)
        {
            var pList = p?.GetParameters() ?? [];
            var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandTimeout = ConexionTimeOut;
            cmd.CommandType = CommandType.Text;

            if (ConexionCommandResolver.Resolve(sp, commandType) == CommandType.StoredProcedure)
            {
                bound = pList;
                cmd.CommandText = pList.Count > 0
                    ? $"{{CALL {sp}({string.Join(",", pList.Select(_ => "?"))})}}"
                    : $"{{CALL {sp}}}";
            }
            else
            {
                if (pList.Any(x => x.Direction != ParameterDirection.Input))
                    throw new NotSupportedException("ConexionOdbc: los parámetros OUTPUT solo se soportan en stored procedures, no en texto SQL.");

                bound = [];
                cmd.CommandText = BindNamed(sp, pList, bound);   // en el texto: @nombre (se convierte a ?)
            }

            foreach (var cp in bound)
            {
                var (precision, scale) = cp.DecimalFacets();
                var texto = cp.Type is DbType.DateTime2 or DbType.DateTimeOffset;
                cmd.Parameters.Add(new OdbcParameter
                {
                    OdbcType  = ToOdbcType(cp.Type),
                    Value     = ToOdbcValue(cp),
                    Size      = texto && cp.Size == 0 ? 40 : cp.Size,
                    Direction = cp.Direction,
                    Precision = precision,
                    Scale     = scale,
                });
            }

            return cmd;
        }

        // ODBC puebla los output params al cerrar el reader; sincroniza por posición (los `bound` en orden de enlace).
        private static void SyncOutputs(OdbcCommand cmd, List<ConexionParameter> bound)
        {
            for (int i = 0; i < Math.Min(cmd.Parameters.Count, bound.Count); i++)
                bound[i].Value = cmd.Parameters[i].Value;
        }

        private static Result ParseResult(ConexionParameters? p) => ConexionMapper.BuildResult(p);

        private static List<T> MapRows<T>(OdbcDataReader reader) => ConexionMapper.Map<T>(reader);

        // --- API pública ---

        public Result Execute(string sp, ConexionParameters? p = null, CommandType? commandType = null)
        {
            Run(sp, p, commandType, cmd => cmd.ExecuteNonQuery());
            return ParseResult(p);
        }

        public ResultList<T> ExecuteWithResults<T>(string sp, ConexionParameters? p = null, CommandType? commandType = null)
        {
            var lst = Run(sp, p, commandType, cmd => { using var reader = cmd.ExecuteReader(); return MapRows<T>(reader); });
            var r = ParseResult(p);
            return new ResultList<T>(r.Value, r.Message) { Data = lst, Code = r.Code, Bag = r.Bag };
        }

        public Result ExecuteWithResults(string sp, ConexionParameters? p, Action<ConexionCastableRow> callback, CommandType? commandType = null)
        {
            Run(sp, p, commandType, cmd =>
            {
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    callback(new ConexionCastableRow(reader));
                return 0;
            });
            return ParseResult(p);
        }

        public Result<T?> ExecuteToObject<T>(string sp, ConexionParameters? p = null, CommandType? commandType = null)
        {
            var lst = Run(sp, p, commandType, cmd => { using var reader = cmd.ExecuteReader(); return ConexionMapper.Map<T>(reader, firstOnly: true); });
            var r = ParseResult(p);
            return new Result<T?>(r.Value, r.Message) { Data = lst.FirstOrDefault(), Code = r.Code, Bag = r.Bag };
        }

        public Castable ExecuteScalar(string sp, ConexionParameters? p = null, CommandType? commandType = null)
        {
            var val = Run(sp, p, commandType, cmd => cmd.ExecuteScalar());
            return new Castable(val is DBNull or null ? DBNull.Value : val);
        }

        public Result<T> ExecuteScalar<T>(string sp, ConexionParameters? p = null, CommandType? commandType = null)
        {
            var val = Run(sp, p, commandType, cmd => cmd.ExecuteScalar());
            var r = ParseResult(p);
            return new Result<T>(r.Value, r.Message) { Data = ConexionConversion.ConvertirScalar<T>(val), Code = r.Code, Bag = r.Bag };
        }

        /// <summary>
        /// Como <see cref="ExecuteScalar{T}"/> pero devuelve el valor directamente.
        /// Lanza <see cref="ConexionResultException"/> si el SP reporta fallo (Value == false).
        /// </summary>
        public T ExecuteScalarValue<T>(string sp, ConexionParameters? p = null, CommandType? commandType = null)
        {
            var r = ExecuteScalar<T>(sp, p, commandType);

            if (!r.Value) throw new ConexionResultException(r.Message, r.Code, r.Bag);

            return r.Data!;
        }

        public Result RecordsetsExecute(string sp, ConexionParameters? p = null, CommandType? commandType = null)
        {
            var sets = new Queue<object>();
            Run(sp, p, commandType, cmd =>
            {
                using var reader = cmd.ExecuteReader();
                do
                {
                    var rows = new List<Dictionary<string, object>>();
                    while (reader.Read())
                    {
                        var row = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < reader.FieldCount; i++)
                            row[reader.GetName(i)] = ConexionMapper.IsNull(reader, i) ? DBNull.Value : ConexionMapper.ReadValue(reader, i);
                        rows.Add(row);
                    }
                    sets.Enqueue(rows);
                } while (reader.NextResult());
                return 0;
            });
            _resultsets = sets;
            return ParseResult(p);
        }

        public List<T>? RecordsetsResults<T>() where T : new()
        {
            if (!_resultsets.TryDequeue(out var raw)) return null;
            if (raw is IEnumerable<T> typed) return typed.ToList();

            var sourceList = (raw as IEnumerable)?.Cast<object>().ToList() ?? [];
            var props = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(x => x.CanWrite).ToArray();

            return sourceList.Select(src =>
            {
                var obj = new T();
                var dict = src as IDictionary<string, object>;
                foreach (var prop in props)
                {
                    var name = prop.GetCustomAttribute<ConexionColumnAttribute>()?.Name ?? prop.Name;
                    if (dict != null && dict.TryGetValue(name, out var val) && val is not DBNull)
                        prop.SetValue(obj, ConexionConversion.Convertir(val, prop.PropertyType));
                }
                return obj;
            }).ToList();
        }
    }

    // ponytail: alternativa a Conexion para SQL Server 2008 en Linux.
    // ODBC Driver 18 con Encrypt=no evita el bug de negociación TLS de SqlClient.
    public class ConexionOdbc : ConexionOdbcBase
    {
        private readonly string _odbcCs;

        public ConexionOdbc(string sqlConnectionString)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(sqlConnectionString);
            _odbcCs = ToOdbcCs(sqlConnectionString);
        }

        // Valores entre llaves ({...}) para que ';' o '}' en el password no rompan la cadena.
        private static string Esc(string? v) => "{" + (v ?? "").Replace("}", "}}") + "}";

        private static string ToOdbcCs(string sqlCs)
        {
            var b = new SqlConnectionStringBuilder(sqlCs);
            var auth = b.IntegratedSecurity ? "Trusted_Connection=yes" : $"UID={Esc(b.UserID)};PWD={Esc(b.Password)}";
            return $"Driver={{ODBC Driver 18 for SQL Server}};Server={Esc(b.DataSource)};Database={Esc(b.InitialCatalog)};{auth};Encrypt=no;TrustServerCertificate=yes;";
        }

        protected override T Run<T>(string sp, ConexionParameters? p, CommandType? commandType, Func<OdbcCommand, T> body)
        {
            using var conn = new OdbcConnection(_odbcCs);
            conn.Open();
            return RunOn(conn, null, sp, p, commandType, body);
        }

        /// <summary>
        /// Abre una conexión y una transacción. Todas las llamadas del objeto devuelto comparten ambas.
        /// Si se libera sin <see cref="ConexionOdbcTransaction.Commit"/> se hace Rollback.
        /// </summary>
        public ConexionOdbcTransaction BeginTransaction(IsolationLevel isolationLevel = IsolationLevel.ReadCommitted)
        {
            var conn = new OdbcConnection(_odbcCs);
            try
            {
                conn.Open();
                return new ConexionOdbcTransaction(conn, conn.BeginTransaction(isolationLevel), ConexionTimeOut);
            }
            catch
            {
                conn.Dispose();
                throw;
            }
        }
    }

    /// <summary>Transacción ODBC sobre una sola conexión. Se obtiene con <see cref="ConexionOdbc.BeginTransaction"/>.</summary>
    public sealed class ConexionOdbcTransaction : ConexionOdbcBase, IDisposable
    {
        private readonly OdbcConnection _conn;
        private readonly OdbcTransaction _tx;
        private readonly object _gate = new();
        private bool _completed;

        internal ConexionOdbcTransaction(OdbcConnection conn, OdbcTransaction tx, int timeout)
        {
            _conn = conn;
            _tx = tx;
            ConexionTimeOut = timeout;
        }

        public bool IsCompleted => _completed;
        public IsolationLevel IsolationLevel => _tx.IsolationLevel;

        protected override T Run<T>(string sp, ConexionParameters? p, CommandType? commandType, Func<OdbcCommand, T> body)
        {
            lock (_gate)
            {
                if (_completed) throw new InvalidOperationException("La transacción ya terminó (Commit o Rollback).");
                return RunOn(_conn, _tx, sp, p, commandType, body);
            }
        }

        public void Commit()
        {
            lock (_gate)
            {
                if (_completed) throw new InvalidOperationException("La transacción ya terminó (Commit o Rollback).");
                _tx.Commit();
                _completed = true;
            }
        }

        public void Rollback()
        {
            lock (_gate)
            {
                if (_completed) throw new InvalidOperationException("La transacción ya terminó (Commit o Rollback).");
                _completed = true;
                _tx.Rollback();
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (!_completed)
                {
                    _completed = true;
                    try { _tx.Rollback(); } catch { /* conexión ya cerrada: el servidor hizo rollback */ }
                }
                _tx.Dispose();
                _conn.Dispose();
            }
        }
    }
}
