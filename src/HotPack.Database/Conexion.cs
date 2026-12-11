using Microsoft.Data.SqlClient;
using System.Data;
using HotPack.Classes;

namespace HotPack.Database
{
    /// <summary>
    /// Acceso a SQL Server con SqlClient. Cada llamada abre y cierra su propia conexión.
    /// Para varias operaciones atómicas use <see cref="BeginTransactionAsync"/>.
    /// Los métodos Execute* están en <see cref="ConexionBase"/>.
    /// </summary>
    public class Conexion : ConexionBase
    {
        private readonly string connectionString;

        public Conexion(string connectionString)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
            this.connectionString = connectionString;
        }

        protected override async Task<Result> RunAsync(string query, ConexionParameters? parameters, CommandType? commandType, int? commandTimeout, Func<SqlCommand, Task> execute, CancellationToken cancellationToken)
        {
            using var conexion = new SqlConnection(connectionString);

            await conexion.OpenAsync(cancellationToken);

            return await RunOnAsync(conexion, null, query, parameters, commandType, commandTimeout, execute, cancellationToken);
        }

        /// <summary>
        /// Abre una conexión y una transacción. Todas las llamadas del objeto devuelto comparten ambas.
        /// Si se libera sin <see cref="ConexionTransaction.CommitAsync"/> se hace Rollback.
        /// </summary>
        public async Task<ConexionTransaction> BeginTransactionAsync(IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            var conexion = new SqlConnection(connectionString);

            try
            {
                await conexion.OpenAsync(cancellationToken);
                var tx = (SqlTransaction)await conexion.BeginTransactionAsync(isolationLevel, cancellationToken);

                return new ConexionTransaction(conexion, tx);
            }
            catch
            {
                await conexion.DisposeAsync();
                throw;
            }
        }
    }
}
