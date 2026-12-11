using System.Data;

namespace HotPack.Database.Tests;

/// <summary>ExecuteScalarValueAsync / ExecuteScalarValue: devuelven el valor directo y lanzan si Value es false.</summary>
[Collection("db")]
public class ScalarValueTests(DbFixture fx)
{
    private static ConexionParameters P(bool ok) =>
        new ConexionParameters().Add("ok", ConexionDbType.Bit, ok)
            .AddOutput("pResultado", ConexionDbType.Bit).AddOutput("pMsg", ConexionDbType.VarChar, 300).AddOutput("pCodigo", ConexionDbType.Int);

    [SkippableFact]
    public async Task Devuelve_el_valor_directo()
    {
        fx.RequireDb();
        var db = new Conexion(fx.Cs);

        int total = await db.ExecuteScalarValueAsync<int>("select count(*) from T", null, CommandType.Text);
        Assert.Equal(3, total);

        int valor = await db.ExecuteScalarValueAsync<int>("pScalar", P(true));
        Assert.Equal(42, valor);
    }

    [SkippableFact]
    public async Task Lanza_si_el_SP_reporta_fallo_con_mensaje_y_codigo()
    {
        fx.RequireDb();
        var db = new Conexion(fx.Cs);

        var ex = await Assert.ThrowsAsync<ConexionResultException>(() => db.ExecuteScalarValueAsync<int>("pScalar", P(false)));
        Assert.Equal("no se pudo", ex.Message);
        Assert.Equal(55, ex.Code);
    }

    [SkippableFact]
    public async Task Scalar_NULL_con_tipo_anulable()
    {
        fx.RequireDb();
        Assert.Null(await new Conexion(fx.Cs).ExecuteScalarValueAsync<int?>("select cast(null as int)", null, CommandType.Text));
    }

    [SkippableFact]
    public async Task Funciona_dentro_de_una_transaccion_y_respeta_el_token()
    {
        fx.RequireDb();
        await using var tx = await new Conexion(fx.Cs).BeginTransactionAsync();
        Assert.Equal(42, await tx.ExecuteScalarValueAsync<int>("pScalar", P(true)));
        await Assert.ThrowsAsync<ConexionResultException>(() => tx.ExecuteScalarValueAsync<int>("pScalar", P(false)));
        Assert.False(tx.IsCompleted);   // el fallo del SP no termina la transacción

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tx.ExecuteScalarValueAsync<int>("select 1", null, CommandType.Text, cancellationToken: cts.Token));
    }

    [SkippableFact]
    public void Odbc_devuelve_valor_y_lanza_si_falla()
    {
        fx.RequireDb();
        var od = new ConexionOdbc(fx.Cs);
        try { Assert.Equal(42, od.ExecuteScalarValue<int>("pScalar", P(true))); }
        catch (System.Data.Odbc.OdbcException ex) when (ex.Message.Contains("Data source name not found") || ex.Message.Contains("driver"))
        {
            Skip.If(true, "ODBC Driver 18 no instalado: " + ex.Message);
        }

        var e = Assert.Throws<ConexionResultException>(() => od.ExecuteScalarValue<int>("pScalar", P(false)));
        Assert.Equal("no se pudo", e.Message);
        Assert.Equal(55, e.Code);
    }
}
