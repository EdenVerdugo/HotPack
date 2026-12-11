using System.Data;

namespace HotPack.Database.Tests;

/// <summary>
/// Todos los Execute* aceptan stored procedures y texto SQL (SELECT, INSERT/UPDATE/DELETE, EXEC...) sin indicar
/// el CommandType: un nombre solo = SP; cualquier otra cosa = texto.
/// </summary>
[Collection("db")]
public class TextAndProcTests(DbFixture fx)
{
    private Conexion Db => new(fx.Cs);

    private ConexionOdbc Odbc()
    {
        fx.RequireDb();
        var od = new ConexionOdbc(fx.Cs);
        try { od.ExecuteScalar<int>("select 1"); }
        catch (System.Data.Odbc.OdbcException ex) when (ex.Message.Contains("Data source name not found") || ex.Message.Contains("driver"))
        {
            Skip.If(true, "ODBC Driver 18 no instalado: " + ex.Message);
        }
        return od;
    }

    [Theory]
    [InlineData("ProcCat", CommandType.StoredProcedure)]
    [InlineData("dbo.ProcCat", CommandType.StoredProcedure)]
    [InlineData("[dbo].[Proc Cat]", CommandType.StoredProcedure)]
    [InlineData("srv.db.dbo.ProcCat", CommandType.StoredProcedure)]
    [InlineData("  pSel ", CommandType.StoredProcedure)]
    [InlineData("select 1", CommandType.Text)]
    [InlineData("SELECT * FROM T", CommandType.Text)]
    [InlineData("exec pSel", CommandType.Text)]
    [InlineData("insert T values (1)", CommandType.Text)]
    [InlineData("with x as (select 1 a) select * from x", CommandType.Text)]
    public void Autodeteccion(string query, CommandType esperado) =>
        Assert.Equal(esperado, ConexionCommandResolver.Resolve(query, null));

    [Fact]
    public void El_tipo_explicito_manda() =>
        Assert.Equal(CommandType.Text, ConexionCommandResolver.Resolve("pSel", CommandType.Text));

    // ---------- SqlClient: SELECT directo en cada Execute* (sin CommandType) ----------

    [SkippableFact]
    public async Task Select_directo_en_todos_los_metodos()
    {
        fx.RequireDb();
        var db = Db;
        var p = () => new ConexionParameters().Add("id", ConexionDbType.Int, 2);     // sin '@' en el nombre

        // lista tipada
        var lista = await db.ExecuteWithResultsAsync<Fila>("select Id, Nombre from T where Id >= @id order by Id", p());
        Assert.Equal([2, 3], lista.Data!.Select(x => x.Id));

        // objeto
        var uno = await db.ExecuteToObjectAsync<Fila>("select top 1 Id, Nombre from T where Id = @id", p());
        Assert.Equal("b", uno.Data!.Nombre);

        // escalar (Result y valor directo)
        Assert.Equal(2, (await db.ExecuteScalarAsync<int>("select count(*) from T where Id >= @id", p())).Data);
        Assert.Equal(2, await db.ExecuteScalarValueAsync<int>("select count(*) from T where Id >= @id", p()));

        // callback por fila y DataTable
        var suma = 0;
        await db.ExecuteWithResultsAsync("select Id from T", null, row => suma += row["Id"].ToInt32());
        Assert.Equal(6, suma);
        var dt = new DataTable();
        await db.ExecuteWithResultsAsync("select * from T", null, dt);
        Assert.Equal(3, dt.Rows.Count);

        // varios recordsets en texto
        List<int> a = []; List<string> b = [];
        await db.ExecuteWithMultipleResultsAsync("select Id from T; select Nombre from T", null, async rd =>
        {
            a = await rd.ResultsAsync<int>();
            b = await rd.ResultsAsync<string>();
        });
        Assert.Equal((3, 3), (a.Count, b.Count));

        var multi = await db.ExecuteWithMultipleResultsAsync("select 1 a; select 2 b", null, async rd => (await rd.ResultsAsync<int>()).Single() + (await rd.ResultsAsync<int>()).Single());
        Assert.Equal(3, multi.Data);
    }

    [SkippableFact]
    public async Task Stored_procedure_sigue_funcionando_sin_CommandType()
    {
        fx.RequireDb();
        var p = new ConexionParameters().AddOutput("pResultado", ConexionDbType.Bit).AddOutput("pMsg", ConexionDbType.VarChar, 300)
            .AddOutput("pCodigo", ConexionDbType.Int).AddOutput("pTotal", ConexionDbType.Decimal).AddOutput("pNuevo", ConexionDbType.Int);
        var r = await Db.ExecuteWithResultsAsync<Fila>("pSel", p);
        Assert.True(r.Value);
        Assert.Equal(3, r.Data!.Count);
    }

    [SkippableFact]
    public async Task Dml_en_texto_informa_filas_afectadas_y_exec_funciona()
    {
        fx.RequireDb();
        var id = 7000 + Random.Shared.Next(1, 900);
        var ins = await Db.ExecuteAsync("insert Tx(Id, Nombre) values (@id, @n)", new ConexionParameters().Add("id", ConexionDbType.Int, id).Add("n", ConexionDbType.VarChar, "x"));
        Assert.Equal(1, ins.Data);

        var upd = await Db.ExecuteAsync("update Tx set Nombre = @n where Id = @id", new ConexionParameters().Add("id", ConexionDbType.Int, id).Add("n", ConexionDbType.VarChar, "y"));
        Assert.Equal(1, upd.Data);

        var texto = await Db.ExecuteScalarValueAsync<string>("select Nombre from Tx where Id = @id", new ConexionParameters().Add("id", ConexionDbType.Int, id));
        Assert.Equal("y", texto);

        var del = await Db.ExecuteAsync("delete from Tx where Id = @id", new ConexionParameters().Add("id", ConexionDbType.Int, id));
        Assert.Equal(1, del.Data);

        // EXEC como texto
        var ex = await Db.ExecuteWithResultsAsync<Fila>("exec pSel @pResultado out, @pMsg out, @pCodigo out, @pTotal out, @pNuevo out",
            new ConexionParameters().AddOutput("pResultado", ConexionDbType.Bit).AddOutput("pMsg", ConexionDbType.VarChar, 300)
                .AddOutput("pCodigo", ConexionDbType.Int).AddOutput("pTotal", ConexionDbType.Decimal).AddOutput("pNuevo", ConexionDbType.Int));
        Assert.True(ex.Value);
        Assert.Equal(7, ex.Code);
    }

    [SkippableFact]
    public async Task Texto_dentro_de_una_transaccion()
    {
        fx.RequireDb();
        var id = 7000 + Random.Shared.Next(1, 900);
        await using (var tx = await Db.BeginTransactionAsync())
        {
            await tx.ExecuteAsync("insert Tx(Id, Nombre) values (@id, 'tx')", new ConexionParameters().Add("id", ConexionDbType.Int, id));
            Assert.Equal(1, await tx.ExecuteScalarValueAsync<int>("select count(*) from Tx where Id = @id", new ConexionParameters().Add("id", ConexionDbType.Int, id)));
        }
        Assert.Equal(0, await Db.ExecuteScalarValueAsync<int>("select count(*) from Tx where Id = @id", new ConexionParameters().Add("id", ConexionDbType.Int, id)));
    }

    // ---------- ODBC ----------

    [SkippableFact]
    public void Odbc_select_directo_en_todos_los_metodos()
    {
        var od = Odbc();
        var p = () => new ConexionParameters().Add("id", ConexionDbType.Int, 2);

        Assert.Equal([2, 3], od.ExecuteWithResults<Fila>("select Id, Nombre from T where Id >= @id order by Id", p()).Data!.Select(x => x.Id));
        Assert.Equal("b", od.ExecuteToObject<Fila>("select top 1 Id, Nombre from T where Id = @id", p()).Data!.Nombre);
        Assert.Equal(2, od.ExecuteScalar<int>("select count(*) from T where Id >= @id", p()).Data);
        Assert.Equal(2, od.ExecuteScalarValue<int>("select count(*) from T where Id >= @id", p()));
        Assert.Equal(2, od.ExecuteScalar("select count(*) from T where Id >= @id", p()).ToInt32());

        var suma = 0;
        od.ExecuteWithResults("select Id from T", null, row => suma += row["Id"].ToInt32());
        Assert.Equal(6, suma);

        od.RecordsetsExecute("select Id from T; select Nombre from T");
        Assert.Equal(3, od.RecordsetsResults<Fila>()!.Count);
        Assert.Equal(3, od.RecordsetsResults<Fila>()!.Count);
    }

    [SkippableFact]
    public void Odbc_parametro_repetido_y_arroba_dentro_de_literal()
    {
        var od = Odbc();
        var p = new ConexionParameters().Add("id", ConexionDbType.Int, 2);

        // @id aparece dos veces; '@id' y '@correo' dentro del literal y el comentario no son parámetros
        var n = od.ExecuteScalar<int>("select count(*) from T where Id = @id or Id = @id + 1 /* @id */ -- @id\n and '@id' = '@id'", p);
        Assert.Equal(2, n.Data);
    }

    [SkippableFact]
    public void Odbc_dml_y_transaccion_con_texto()
    {
        var od = Odbc();
        var id = 7000 + Random.Shared.Next(1, 900);
        var p = () => new ConexionParameters().Add("id", ConexionDbType.Int, id);

        using (var tx = od.BeginTransaction())
        {
            tx.Execute("insert Tx(Id, Nombre) values (@id, 'odbc')", p());
            Assert.Equal(1, tx.ExecuteScalarValue<int>("select count(*) from Tx where Id = @id", p()));
            // sin Commit: rollback
        }
        Assert.Equal(0, od.ExecuteScalarValue<int>("select count(*) from Tx where Id = @id", p()));
    }

    [SkippableFact]
    public void Odbc_output_en_texto_da_un_error_claro()
    {
        var od = Odbc();
        var p = new ConexionParameters().AddOutput("x", ConexionDbType.Int);
        var ex = Assert.Throws<NotSupportedException>(() => od.Execute("select 1", p));
        Assert.Contains("OUTPUT", ex.Message);
    }

    [SkippableFact]
    public void Odbc_stored_procedure_sigue_funcionando_sin_CommandType()
    {
        var od = Odbc();
        var p = new ConexionParameters().AddOutput("pResultado", ConexionDbType.Bit).AddOutput("pMsg", ConexionDbType.VarChar, 300)
            .AddOutput("pCodigo", ConexionDbType.Int).AddOutput("pTotal", ConexionDbType.Decimal, "total").AddOutput("pNuevo", ConexionDbType.Int);
        var r = od.ExecuteWithResults<Fila>("pSel", p);
        Assert.True(r.Value);
        Assert.Equal(7, r.Code);
    }
}
