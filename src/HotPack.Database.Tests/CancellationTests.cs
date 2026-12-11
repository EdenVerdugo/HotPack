using System.Data;
using System.Diagnostics;

namespace HotPack.Database.Tests;

/// <summary>CancellationToken en Conexion / ConexionTransaction.</summary>
[Collection("db")]
public class CancellationTests(DbFixture fx)
{
    private Conexion Db => new(fx.Cs);

    [SkippableFact]
    public async Task Token_ya_cancelado_lanza_sin_ejecutar()
    {
        fx.RequireDb();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Db.ExecuteAsync("select 1", null, CommandType.Text, cancellationToken: cts.Token));
    }

    [SkippableFact]
    public async Task Cancelar_una_consulta_larga_la_interrumpe_en_el_servidor()
    {
        fx.RequireDb();
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        var sw = Stopwatch.StartNew();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Db.ExecuteAsync("WAITFOR DELAY '00:00:20'", null, CommandType.Text, cancellationToken: cts.Token));

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"tardó {sw.Elapsed}: no se canceló el comando");
    }

    [SkippableFact]
    public async Task Cancelar_durante_la_lectura_de_filas_lanza_OperationCanceled()
    {
        fx.RequireDb();
        using var cts = new CancellationTokenSource();
        var filas = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Db.ExecuteWithResultsAsync("select a.object_id from sys.all_objects a cross join sys.all_objects b", null, row =>
            {
                if (++filas == 10) cts.Cancel();
            }, CommandType.Text, cancellationToken: cts.Token));

        Assert.True(filas < 5_000_000);   // se detuvo: no leyó el producto cartesiano completo
    }

    [SkippableFact]
    public async Task Cancelar_con_ExecuteWithResultsAsync_T_y_multiples_recordsets()
    {
        fx.RequireDb();
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Db.ExecuteWithResultsAsync<int>("WAITFOR DELAY '00:00:20'; select 1", null, CommandType.Text, cancellationToken: cts.Token));

        using var cts2 = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Db.ExecuteWithMultipleResultsAsync("pMulti", null, async rd =>
            {
                await rd.ResultsAsync<int>();
                cts2.Cancel();                    // el siguiente ResultsAsync debe observar el token
                await rd.ResultsAsync<string>();
            }, cancellationToken: cts2.Token));
    }

    [SkippableFact]
    public async Task Sin_token_todo_sigue_funcionando()
    {
        fx.RequireDb();
        Assert.Equal(3, (await Db.ExecuteScalarAsync<int>("select count(*) from T", null, CommandType.Text)).Data);
    }

    [SkippableFact]
    public async Task Cancelar_dentro_de_una_transaccion_permite_hacer_rollback()
    {
        fx.RequireDb();
        var id = 9000 + Random.Shared.Next(1, 900);
        await using (var tx = await Db.BeginTransactionAsync())
        {
            await tx.ExecuteAsync("pTxIns", new ConexionParameters().Add("id", ConexionDbType.Int, id).Add("n", ConexionDbType.VarChar, "x").AddOutput("pResultado", ConexionDbType.Bit));

            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                tx.ExecuteAsync("WAITFOR DELAY '00:00:20'", null, CommandType.Text, cancellationToken: cts.Token));

            Assert.False(tx.IsCompleted);          // cancelar un comando no termina la transacción
            await tx.RollbackAsync();
        }

        var cuantos = await Db.ExecuteScalarAsync<int>($"select count(*) from Tx where Id={id}", null, CommandType.Text);
        Assert.Equal(0, cuantos.Data);
    }

    [SkippableFact]
    public async Task Cancelar_la_espera_de_la_compuerta_de_la_transaccion()
    {
        fx.RequireDb();
        await using var tx = await Db.BeginTransactionAsync();

        using var larga = new CancellationTokenSource();
        var enCurso = tx.ExecuteAsync("WAITFOR DELAY '00:00:03'", null, CommandType.Text);   // ocupa la conexión
        using var espera = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            tx.ExecuteAsync("select 1", null, CommandType.Text, cancellationToken: espera.Token));   // esperando turno

        await enCurso;
    }
}
