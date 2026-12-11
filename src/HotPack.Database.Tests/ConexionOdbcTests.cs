namespace HotPack.Database.Tests;

/// <summary>Pruebas de ConexionOdbc. Requieren además "ODBC Driver 18 for SQL Server" (si no está, se omiten).</summary>
[Collection("db")]
public class ConexionOdbcTests(DbFixture fx)
{
    private ConexionOdbc Odbc()
    {
        fx.RequireDb();
        var od = new ConexionOdbc(fx.Cs);
        try { od.ExecuteScalar("pNull", new ConexionParameters().AddOutput("pResultado", ConexionDbType.Bit).AddOutput("pMsg", ConexionDbType.VarChar, 10)); }
        catch (System.Data.Odbc.OdbcException ex) when (ex.Message.Contains("Data source name not found") || ex.Message.Contains("driver"))
        {
            Skip.If(true, "ODBC Driver 18 no instalado: " + ex.Message);
        }
        return od;
    }

    private static ConexionParameters Sel() =>
        new ConexionParameters().AddOutput("pResultado", ConexionDbType.Bit).AddOutput("pMsg", ConexionDbType.VarChar, 300)
            .AddOutput("pCodigo", ConexionDbType.Int).AddOutput("pTotal", ConexionDbType.Decimal, "total").AddOutput("pNuevo", ConexionDbType.Int, "nuevo");

    [SkippableFact]
    public void Mapeo_outputs_y_tipos_incluyendo_time()
    {
        var r = Odbc().ExecuteWithResults<Fila>("pSel", Sel());

        Assert.True(r.Value);
        Assert.Equal(7, r.Code);
        Assert.Equal(12345.67m, Convert.ToDecimal(r.Bag["total"]));
        Assert.Equal(3, r.Data!.Count);
        Assert.Equal(new TimeOnly(7, 8, 9), r.Data[0].Hora);   // 'time' no lo soporta System.Data.Odbc: se lee como texto
        Assert.Equal(Estado.Activo, r.Data[0].Estado);
    }

    [SkippableFact]
    public void Output_NULL_y_codigo_no_convertible()
    {
        var od = Odbc();
        Assert.False(od.ExecuteWithResults<int>("pNull", new ConexionParameters().AddOutput("pResultado", ConexionDbType.Bit).AddOutput("pMsg", ConexionDbType.VarChar, 300)).Value);

        var p = new ConexionParameters().Add("pCodigoCliente", ConexionDbType.Int, 5).AddOutput("pCodigoBarras", ConexionDbType.VarChar, 20, "barras");
        Assert.Equal("ABC", od.Execute("pCodigoCli", p).Bag["barras"]);
    }

    [SkippableFact]
    public void Recordsets_y_ToObject_sin_filas()
    {
        var od = Odbc();
        od.RecordsetsExecute("pMulti");
        Assert.Equal(3, od.RecordsetsResults<Fila>()!.Count);
        Assert.Null(od.ExecuteToObject<Fila>("pNoRows", new ConexionParameters().AddOutput("pResultado", ConexionDbType.Bit)).Data);
    }

    [SkippableFact]
    public void Datetime2_y_datetimeoffset_no_pierden_precision()
    {
        var dt = new DateTime(2024, 5, 6, 7, 8, 9).AddTicks(1234567);
        var off = new DateTimeOffset(dt, TimeSpan.FromHours(-6));
        var p = new ConexionParameters().Add("d", ConexionDbType.DateTime2, dt).Add("o", ConexionDbType.DateTimeOffset, off)
            .AddOutput("dOut", ConexionDbType.DateTime2, "dOut").AddOutput("oOut", ConexionDbType.DateTimeOffset, "oOut");

        var r = Odbc().ExecuteWithResults<DtRow>("pDt", p);
        Assert.Equal(dt, r.Data![0].D);
        Assert.Equal(off, r.Data[0].O);
        Assert.Equal(dt, Convert.ToDateTime(r.Bag["dOut"]));
    }
}
