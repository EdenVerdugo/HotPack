using HotPack.Classes;
using Microsoft.Data.SqlClient;
using System.Data;

namespace HotPack.Database
{
    /// <summary>
    /// Transacción sobre una sola conexión (SqlClient). Se obtiene con <see cref="Conexion.BeginTransactionAsync"/>.
    /// Tiene los mismos métodos Execute* que <see cref="Conexion"/>; las llamadas se ejecutan de una en una.
    /// </summary>
    /// <example>
    /// await using var tx = await db.BeginTransactionAsync();
    /// var r = await tx.ExecuteAsync("ProcInsertaEncabezado", p1);
    /// if (!r.Value) return r;               // al salir sin Commit se hace Rollback
    /// await tx.ExecuteAsync("ProcInsertaDetalle", p2);
    /// await tx.CommitAsync();
    /// </example>
    public sealed class ConexionTransaction : ConexionBase, IAsyncDisposable
    {
        private readonly SqlConnection _conexion;
        private readonly SqlTransaction _transaction;
        private readonly SemaphoreSlim _gate = new(1, 1);   // una conexión no admite comandos simultáneos
        private bool _completed;

        internal ConexionTransaction(SqlConnection conexion, SqlTransaction transaction)
        {
            _conexion = conexion;
            _transaction = transaction;
        }

        /// <summary>true si ya se hizo Commit o Rollback.</summary>
        public bool IsCompleted => _completed;

        public IsolationLevel IsolationLevel => _transaction.IsolationLevel;

        protected override async Task<Result> RunAsync(string query, ConexionParameters? parameters, CommandType? commandType, int? commandTimeout, Func<SqlCommand, Task> execute, CancellationToken cancellationToken)
        {
            await _gate.WaitAsync(cancellationToken);
            try
            {
                if (_completed) throw new InvalidOperationException("La transacción ya terminó (Commit o Rollback).");

                return await RunOnAsync(_conexion, _transaction, query, parameters, commandType, commandTimeout, execute, cancellationToken);
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken);
            try
            {
                if (_completed) throw new InvalidOperationException("La transacción ya terminó (Commit o Rollback).");

                await _transaction.CommitAsync(cancellationToken);
                _completed = true;
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken);
            try
            {
                if (_completed) throw new InvalidOperationException("La transacción ya terminó (Commit o Rollback).");

                _completed = true;
                await _transaction.RollbackAsync(cancellationToken);
            }
            finally
            {
                _gate.Release();
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (!_completed)
            {
                _completed = true;
                try { await _transaction.RollbackAsync(); }
                catch { /* la conexión pudo cerrarse por un error grave: el servidor ya hizo rollback */ }
            }

            await _transaction.DisposeAsync();
            await _conexion.DisposeAsync();
            _gate.Dispose();
        }
    }
}
