using System.Data;

namespace HotPack.Database.Tests;

/// <summary>Transacciones: Conexion.BeginTransactionAsync y ConexionOdbc.BeginTransaction.</summary>
[Collection("db")]
public class TransactionTests(DbFixture fx)
{
    private static int _next = 1000;
    private static int NewId() => Interlocked.Increment(ref _next);

    private static ConexionParameters Ins(int id, string nombre) =>
        new ConexionParameters().Add("id", ConexionDbType.Int, id).Add("n", ConexionDbType.VarChar, nombre).AddOutput("pResultado", ConexionDbType.Bit);

    private async Task<int> Count(params int[] ids) =>
        (await new Conexion(fx.Cs).ExecuteScalarAsync<int>($"select count(*) from Tx where Id in ({string.Join(",", ids)})", null, CommandType.Text)).Data;

    [SkippableFact]
    public async Task Commit_persiste_todo()
    {
        fx.RequireDb();
        int a = NewId(), b = NewId();
        await using (var tx = await new Conexion(fx.Cs).BeginTransactionAsync())
        {
            Assert.True((await tx.ExecuteAsync("pTxIns", Ins(a, "a"))).Value);
            await tx.ExecuteAsync("pTxIns", Ins(b, "b"));
            await tx.CommitAsync();
            Assert.True(tx.IsCompleted);
        }
        Assert.Equal(2, await Count(a, b));
    }

    [SkippableFact]
    public async Task Dispose_sin_commit_hace_rollback()
    {
        fx.RequireDb();
        int a = NewId();
        await using (var tx = await new Conexion(fx.Cs).BeginTransactionAsync())
        {
            await tx.ExecuteAsync("pTxIns", Ins(a, "a"));
        }
        Assert.Equal(0, await Count(a));
    }

    [SkippableFact]
    public async Task Error_a_mitad_revierte_lo_anterior()
    {
        fx.RequireDb();
        int a = NewId();
        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await using var tx = await new Conexion(fx.Cs).BeginTransactionAsync();
            await tx.ExecuteAsync("pTxIns", Ins(a, "a"));
            await tx.ExecuteAsync("pTxIns", Ins(a, "duplicado"));   // viola la PK
            await tx.CommitAsync();
        });
        Assert.Equal(0, await Count(a));
    }

    [SkippableFact]
    public async Task Rollback_explicito_y_uso_posterior_lanza()
    {
        fx.RequireDb();
        int a = NewId();
        await using var tx = await new Conexion(fx.Cs).BeginTransactionAsync();
        await tx.ExecuteAsync("pTxIns", Ins(a, "a"));
        await tx.RollbackAsync();

        Assert.Equal(0, await Count(a));
        await Assert.ThrowsAsync<InvalidOperationException>(() => tx.ExecuteAsync("pTxIns", Ins(a, "b")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => tx.CommitAsync());
    }

    [SkippableFact]
    public async Task Lee_sus_propios_cambios_y_respeta_el_aislamiento()
    {
        fx.RequireDb();
        int a = NewId();
        await using var tx = await new Conexion(fx.Cs).BeginTransactionAsync(IsolationLevel.Serializable);
        Assert.Equal(IsolationLevel.Serializable, tx.IsolationLevel);

        await tx.ExecuteAsync("pTxIns", Ins(a, "a"));
        var dentro = await tx.ExecuteScalarAsync<int>($"select count(*) from Tx where Id={a}", null, CommandType.Text);
        Assert.Equal(1, dentro.Data);
    }

    [SkippableFact]
    public async Task Llamadas_simultaneas_se_serializan()
    {
        fx.RequireDb();
        var ids = Enumerable.Range(0, 5).Select(_ => NewId()).ToArray();
        await using var tx = await new Conexion(fx.Cs).BeginTransactionAsync();
        await Task.WhenAll(ids.Select(id => tx.ExecuteAsync("pTxIns", Ins(id, "x"))));   // una conexión no admite comandos en paralelo
        await tx.CommitAsync();
        Assert.Equal(5, await Count(ids));
    }

    // ---- ODBC ----

    private ConexionOdbc Odbc()
    {
        fx.RequireDb();
        var od = new ConexionOdbc(fx.Cs);
        try { od.Execute("pTxIns", Ins(NewId(), "probe")); }
        catch (System.Data.Odbc.OdbcException ex) when (ex.Message.Contains("Data source name not found") || ex.Message.Contains("driver"))
        {
            Skip.If(true, "ODBC Driver 18 no instalado: " + ex.Message);
        }
        return od;
    }

    [SkippableFact]
    public async Task Odbc_commit_y_rollback()
    {
        var od = Odbc();
        int a = NewId(), b = NewId();

        using (var tx = od.BeginTransaction())
        {
            Assert.True(tx.Execute("pTxIns", Ins(a, "a")).Value);
            tx.Commit();
        }
        using (var tx = od.BeginTransaction(IsolationLevel.Serializable))
        {
            Assert.Equal(IsolationLevel.Serializable, tx.IsolationLevel);
            tx.Execute("pTxIns", Ins(b, "b"));
            // sin Commit: Dispose -> Rollback
        }

        Assert.Equal(1, await Count(a, b));
    }

    [SkippableFact]
    public async Task Odbc_error_revierte_y_uso_posterior_lanza()
    {
        var od = Odbc();
        int a = NewId();

        var tx = od.BeginTransaction();
        tx.Execute("pTxIns", Ins(a, "a"));
        Assert.ThrowsAny<Exception>(() => tx.Execute("pTxIns", Ins(a, "dup")));
        tx.Rollback();
        Assert.Throws<InvalidOperationException>(() => tx.Execute("pTxIns", Ins(a, "x")));
        tx.Dispose();

        Assert.Equal(0, await Count(a));
    }
}
