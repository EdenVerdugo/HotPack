using HotPack.Classes;
using System.Data;

namespace HotPack.Database.Tests;

public enum Estado { Activo, Inactivo }

public class Fila
{
    public int Id { get; set; }
    public decimal Precio { get; set; }
    public bool Activo { get; set; }
    public DateTime Fecha { get; set; }
    public string? Nombre { get; set; }
    public Estado Estado { get; set; }
    public DateOnly Dia { get; set; }
    public TimeOnly Hora { get; set; }
}

public struct FilaStruct { public int Id { get; set; } public string? Nombre { get; set; } }
public class DtRow { public DateTime D { get; set; } public DateTimeOffset O { get; set; } }

/// <summary>Pruebas de integración de Conexion (SqlClient) contra SQL Server.</summary>
[Collection("db")]
public class ConexionTests(DbFixture fx)
{
    private Conexion Db => new(fx.Cs);

    private static ConexionParameters Std()
    {
        var b = new ConexionParametersBuilder();
        b.AddDefaultOutputParam("pResultado", ConexionDbType.Bit);
        b.AddDefaultOutputParam("pMsg", ConexionDbType.VarChar, 300);
        return b.CreateDefault();
    }

    private static ConexionParameters Sel() =>
        Std().AddOutput("pCodigo", ConexionDbType.Int).AddOutput("pTotal", ConexionDbType.Decimal, "total").AddOutput("pNuevo", ConexionDbType.Int, "nuevo");

    [SkippableFact]
    public async Task Mapea_columnas_y_llena_Result_desde_outputs()
    {
        fx.RequireDb();
        var r = await Db.ExecuteWithResultsAsync<Fila>("pSel", Sel());

        Assert.True(r.Value);
        Assert.Equal("ok", r.Message);
        Assert.Equal(7, r.Code);
        Assert.Equal(99, r.Bag["nuevo"]);
        Assert.Equal(3, r.Data!.Count);

        var f = r.Data[0];
        Assert.Equal(Estado.Activo, f.Estado);                 // enum desde texto
        Assert.Equal(new DateOnly(2024, 5, 6), f.Dia);
        Assert.Equal(new TimeOnly(7, 8, 9), f.Hora);
        Assert.Equal(10.55m, f.Precio);
        Assert.Equal(1234567, f.Fecha.Ticks % 10000000);       // datetime2 completo
        Assert.Null(r.Data[2].Nombre);                         // NULL -> null
    }

    [SkippableFact]
    public async Task Output_decimal_conserva_decimales()
    {
        fx.RequireDb();
        var r = await Db.ExecuteWithResultsAsync<Fila>("pSel", Sel());
        Assert.Equal(12345.67m, Convert.ToDecimal(r.Bag["total"]));

        var p = new ConexionParameters().Add("n", ConexionDbType.Int, 1).Add("s", ConexionDbType.NVarChar, "x")
            .Add("d", ConexionDbType.Decimal, 1.2345m).AddOutput("pDec", ConexionDbType.Decimal, "dec");
        var r2 = await Db.ExecuteAsync("pEcho", p);
        Assert.Equal(2.469m, Convert.ToDecimal(r2.Bag["dec"]));
    }

    [SkippableFact]
    public async Task Output_NULL_no_lanza_y_Value_es_false()
    {
        fx.RequireDb();
        var r = await Db.ExecuteWithResultsAsync<int>("pNull", Std());
        Assert.False(r.Value);
        Assert.Equal(1, r.Data![0]);
    }

    [SkippableFact]
    public async Task Output_con_alias_o_no_convertible_no_se_toma_como_Code()
    {
        fx.RequireDb();
        var p = new ConexionParameters().Add("pCodigoCliente", ConexionDbType.Int, 5)
            .AddOutput("pCodigoBarras", ConexionDbType.VarChar, 20, "barras");
        var r = await Db.ExecuteAsync("pCodigoCli", p);
        Assert.Equal("ABC", r.Bag["barras"]);
        Assert.Equal(0, r.Code);
    }

    [SkippableFact]
    public async Task Struct_como_tipo_destino()
    {
        fx.RequireDb();
        var r = await Db.ExecuteWithResultsAsync<FilaStruct>("select Id,Nombre from T order by Id", null, CommandType.Text);
        Assert.Equal(1, r.Data![0].Id);
        Assert.Equal("b", r.Data[1].Nombre);
    }

    [SkippableFact]
    public async Task Sin_filas()
    {
        fx.RequireDb();
        var p = new ConexionParameters().AddOutput("pResultado", ConexionDbType.Bit);
        var lista = await Db.ExecuteWithResultsAsync<Fila>("pNoRows", p);
        Assert.True(lista.Value);
        Assert.Empty(lista.Data!);

        var uno = await Db.ExecuteToObjectAsync<Fila>("pNoRows", new ConexionParameters().AddOutput("pResultado", ConexionDbType.Bit));
        Assert.Null(uno.Data);
    }

    [SkippableFact]
    public async Task Scalar_admite_null_y_anulables()
    {
        fx.RequireDb();
        Assert.Null((await Db.ExecuteScalarAsync<int?>("select cast(null as int)", null, CommandType.Text)).Data);
        Assert.Null((await Db.ExecuteScalarAsync<string>("select Nombre from T where Id=3", null, CommandType.Text)).Data);
        Assert.Equal(3, (await Db.ExecuteScalarAsync<int>("select count(*) from T", null, CommandType.Text)).Data);
    }

    [SkippableFact]
    public async Task Varios_recordsets()
    {
        fx.RequireDb();
        List<int> ids = []; List<string> nombres = [];
        await Db.ExecuteWithMultipleResultsAsync("pMulti", null, async rd =>
        {
            ids = await rd.ResultsAsync<int>();
            nombres = await rd.ResultsAsync<string>();
        });
        Assert.Equal(3, ids.Count);
        Assert.Equal(3, nombres.Count);

        await Assert.ThrowsAnyAsync<Exception>(() => Db.ExecuteWithMultipleResultsAsync("pMulti", null, async rd =>
        {
            await rd.ResultsAsync<int>(); await rd.ResultsAsync<string>(); await rd.ResultsAsync<string>();   // uno de más
        }));
    }

    [SkippableFact]
    public async Task DataTable_y_callback_por_fila()
    {
        fx.RequireDb();
        var dt = new DataTable();
        await Db.ExecuteWithResultsAsync("pSel", Sel(), dt);
        Assert.Equal(3, dt.Rows.Count);

        var suma = 0;
        await Db.ExecuteWithResultsAsync("select Id from T", null, row => suma += row["Id"].ToInt32(), CommandType.Text);
        Assert.Equal(6, suma);
    }

    [SkippableFact]
    public async Task Castable_desde_fila_conserva_fraccion_y_bit()
    {
        fx.RequireDb();
        DateTime fecha = default; bool activo = false;
        await Db.ExecuteWithResultsAsync("select Fecha, Activo from T where Id=1", null, row =>
        {
            fecha = row["Fecha"].ToDateTime();
            activo = row["Activo"].ToBoolean();
        }, CommandType.Text);
        Assert.Equal(1234567, fecha.Ticks % 10000000);
        Assert.True(activo);
    }

    [SkippableFact]
    public async Task Parametros_de_entrada_null_o_sin_valor()
    {
        fx.RequireDb();
        var conNull = new ConexionParameters().Add("n", ConexionDbType.Int, DBNull.Value).Add("s", ConexionDbType.NVarChar, "x")
            .Add("d", ConexionDbType.Decimal, 1m).AddOutput("pDec", ConexionDbType.Decimal);
        Assert.True((await Db.ExecuteAsync("pEcho", conNull)).Value);

        var sinValor = new ConexionParameters().Add(new ConexionParameter { Name = "n", Type = DbType.Int32 })
            .Add("s", ConexionDbType.NVarChar, "x").Add("d", ConexionDbType.Decimal, 1m).AddOutput("pDec", ConexionDbType.Decimal);
        await Db.ExecuteAsync("pEcho", sinValor);   // no debe lanzar "expects parameter ... not supplied"
    }

    [SkippableFact]
    public async Task Datetime2_y_datetimeoffset_ida_y_vuelta()
    {
        fx.RequireDb();
        var dt = new DateTime(2024, 5, 6, 7, 8, 9).AddTicks(1234567);
        var off = new DateTimeOffset(dt, TimeSpan.FromHours(-6));
        var p = new ConexionParameters().Add("d", ConexionDbType.DateTime2, dt).Add("o", ConexionDbType.DateTimeOffset, off)
            .AddOutput("dOut", ConexionDbType.DateTime2, "dOut").AddOutput("oOut", ConexionDbType.DateTimeOffset, "oOut");

        var r = await Db.ExecuteWithResultsAsync<DtRow>("pDt", p);
        Assert.Equal(dt, r.Data![0].D);
        Assert.Equal(off, r.Data[0].O);
        Assert.Equal(dt, (DateTime)r.Bag["dOut"]);
    }

    [SkippableFact]
    public async Task SP_inexistente_lanza()
    {
        fx.RequireDb();
        await Assert.ThrowsAnyAsync<Exception>(() => Db.ExecuteAsync("noExiste"));
    }

    [Fact]
    public void Cadena_vacia_lanza() => Assert.Throws<ArgumentException>(() => new Conexion(" "));
}
