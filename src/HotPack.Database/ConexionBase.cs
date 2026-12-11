using HotPack.Classes;
using Microsoft.Data.SqlClient;
using System.Data;

namespace HotPack.Database
{
    /// <summary>
    /// Métodos de ejecución compartidos por <see cref="Conexion"/> (una conexión por llamada) y
    /// <see cref="ConexionTransaction"/> (una conexión y transacción compartidas).
    /// </summary>
    public abstract class ConexionBase
    {
        // Ejecuta `execute` con un comando ya armado y sincroniza los parámetros OUTPUT.
        // `execute` debe liberar su reader antes de volver: SqlClient solo llena los OUTPUT al cerrarlo.
        protected abstract Task<Result> RunAsync(string query, ConexionParameters? parameters, CommandType? commandType, int? commandTimeout, Func<SqlCommand, Task> execute, CancellationToken cancellationToken);

        protected static async Task<Result> RunOnAsync(SqlConnection conexion, SqlTransaction? transaction, string query, ConexionParameters? parameters, CommandType? commandType, int? commandTimeout, Func<SqlCommand, Task> execute, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            using var cmd = conexion.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = query;
            cmd.CommandType = ConexionCommandResolver.Resolve(query, commandType);
            cmd.CommandTimeout = commandTimeout ?? 30;

            var list = parameters?.GetParameters() ?? [];

            foreach (var p in list)
            {
                var pt = cmd.CreateParameter();
                pt.ParameterName = p.Name;
                pt.DbType = p.Type;
                pt.Value = p.Value ?? DBNull.Value;
                pt.Size = p.Size;
                pt.Direction = p.Direction;

                var (precision, scale) = p.DecimalFacets();
                if (precision > 0 || scale > 0) { pt.Precision = precision; pt.Scale = scale; }

                cmd.Parameters.Add(pt);
            }

            // Cancelar el token cancela el comando en el servidor, también durante lecturas síncronas de filas.
            using var registro = cancellationToken.Register(static c => { try { ((SqlCommand)c!).Cancel(); } catch { /* ya terminó */ } }, cmd);

            try
            {
                await execute(cmd);
            }
            catch (Exception ex) when (cancellationToken.IsCancellationRequested && ex is not OperationCanceledException)
            {
                // SqlClient reporta la cancelación como SqlException ("Operation cancelled by user")
                throw new OperationCanceledException("La operación fue cancelada.", ex, cancellationToken);
            }

            foreach (var p in list)
            {
                if (cmd.Parameters.Contains(p.Name))
                    p.Value = cmd.Parameters[p.Name].Value;
            }

            return ConexionMapper.BuildResult(parameters);
        }

        /// <summary>Ejecuta sin resultados (INSERT/UPDATE/DELETE o SP). <c>Result.Data</c> trae las filas afectadas (int) si el servidor las informa.</summary>
        public async Task<Result> ExecuteAsync(string query, ConexionParameters? parameters = null, CommandType? commandType = null, int? commandTimeout = 30, CancellationToken cancellationToken = default)
        {
            var filas = -1;

            var r = await RunAsync(query, parameters, commandType, commandTimeout, async cmd => filas = await cmd.ExecuteNonQueryAsync(cancellationToken), cancellationToken);

            if (filas >= 0) r.Data = filas;

            return r;
        }

        public Task<Result> ExecuteWithResultsAsync(string query, ConexionParameters? parameters, Action<ConexionCastableRow> action, CommandType? commandType = null, int? commandTimeout = 30, CancellationToken cancellationToken = default)
        {
            return RunAsync(query, parameters, commandType, commandTimeout, async cmd =>
            {
                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

                while (reader.Read())
                {
                    action(new ConexionCastableRow(reader));
                }
            }, cancellationToken);
        }

        public Task<Result> ExecuteWithResultsAsync(string query, ConexionParameters? parameters, DataTable dataTable, CommandType? commandType = null, int? commandTimeout = 30, CancellationToken cancellationToken = default)
        {
            return RunAsync(query, parameters, commandType, commandTimeout, async cmd =>
            {
                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

                dataTable.Load(reader);
            }, cancellationToken);
        }

        public async Task<ResultList<T>> ExecuteWithResultsAsync<T>(string query, ConexionParameters? parameters = null, CommandType? commandType = null, int? commandTimeout = 30, CancellationToken cancellationToken = default)
        {
            List<T> lst = [];

            var r = await RunAsync(query, parameters, commandType, commandTimeout, async cmd =>
            {
                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

                lst = ConexionMapper.Map<T>(reader);
            }, cancellationToken);

            return new ResultList<T>(r) { Data = lst };
        }

        public Task<Result> ExecuteWithMultipleResultsAsync(string query, ConexionParameters? parameters, Func<ConexionMultipleReader, Task> readerFunc, CommandType? commandType = null, int? commandTimeout = 30, CancellationToken cancellationToken = default)
        {
            return RunAsync(query, parameters, commandType, commandTimeout, async cmd =>
            {
                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

                await readerFunc(new ConexionMultipleReader(reader, cancellationToken));
            }, cancellationToken);
        }

        public async Task<Result<T>> ExecuteWithMultipleResultsAsync<T>(string query, ConexionParameters? parameters, Func<ConexionMultipleReader, Task<T>> readerFunc, CommandType? commandType = null, int? commandTimeout = 30, CancellationToken cancellationToken = default)
        {
            T data = default!;

            var r = await RunAsync(query, parameters, commandType, commandTimeout, async cmd =>
            {
                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

                data = await readerFunc(new ConexionMultipleReader(reader, cancellationToken));
            }, cancellationToken);

            return r.Cast(data);
        }

        public async Task<Result<T?>> ExecuteToObjectAsync<T>(string query, ConexionParameters? parameters, CommandType? commandType = null, int? commandTimeout = 30, CancellationToken cancellationToken = default)
        {
            T? item = default;

            var r = await RunAsync(query, parameters, commandType, commandTimeout, async cmd =>
            {
                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

                item = ConexionMapper.Map<T>(reader, firstOnly: true).FirstOrDefault();
            }, cancellationToken);

            return r.Cast<T?>(item);
        }

        public async Task<Result<T>> ExecuteScalarAsync<T>(string query, ConexionParameters? parameters = null, CommandType? commandType = null, int? commandTimeout = 30, CancellationToken cancellationToken = default)
        {
            T? value = default;

            var r = await RunAsync(query, parameters, commandType, commandTimeout, async cmd =>
            {
                value = ConexionConversion.ConvertirScalar<T>(await cmd.ExecuteScalarAsync(cancellationToken));
            }, cancellationToken);

            return r.Cast<T>(value!);
        }

        /// <summary>
        /// Como <see cref="ExecuteScalarAsync{T}"/> pero devuelve el valor directamente.
        /// Lanza <see cref="ConexionResultException"/> si el SP reporta fallo (Value == false).
        /// Un escalar NULL devuelve default(T): use T anulable (int?) para distinguirlo.
        /// </summary>
        public async Task<T> ExecuteScalarValueAsync<T>(string query, ConexionParameters? parameters = null, CommandType? commandType = null, int? commandTimeout = 30, CancellationToken cancellationToken = default)
        {
            var r = await ExecuteScalarAsync<T>(query, parameters, commandType, commandTimeout, cancellationToken);

            if (!r.Value) throw new ConexionResultException(r.Message, r.Code, r.Bag);

            return r.Data!;
        }
    }
}
