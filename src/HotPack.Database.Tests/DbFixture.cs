using Microsoft.Data.SqlClient;

namespace HotPack.Database.Tests;

/// <summary>
/// Crea una base de datos temporal (HotPackTests) con tablas y stored procedures de prueba.
/// Servidor: variable de entorno HOTPACK_TESTS_SERVER o (localdb)\MSSQLLocalDB (autenticación integrada).
/// Si no hay servidor disponible, las pruebas de integración se omiten (Skip), no fallan.
/// </summary>
public class DbFixture : IAsyncLifetime
{
    private const string DbName = "HotPackTests";

    public bool Available { get; private set; }
    public string Cs { get; private set; } = "";
    public string SkipReason { get; private set; } = "";

    private static string Base => $"Server={Environment.GetEnvironmentVariable("HOTPACK_TESTS_SERVER") ?? "(localdb)\\MSSQLLocalDB"};Integrated Security=true;TrustServerCertificate=True;Connect Timeout=15;";

    public static async Task Run(string cs, string sql)
    {
        await using var k = new SqlConnection(cs);
        await k.OpenAsync();
        await using var m = k.CreateCommand();
        m.CommandText = sql;
        await m.ExecuteNonQueryAsync();
    }

    public async Task InitializeAsync()
    {
        try
        {
            var master = Base + "Initial Catalog=master";
            await Run(master, $"IF DB_ID('{DbName}') IS NOT NULL BEGIN ALTER DATABASE {DbName} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {DbName} END; CREATE DATABASE {DbName}");
            Cs = Base + $"Initial Catalog={DbName}";

            await Run(Cs, @"CREATE TABLE T(Id int, Precio decimal(18,2), Activo bit, Fecha datetime2(7), Nombre nvarchar(50) null, Estado varchar(10), Dia date, Hora time);
INSERT T VALUES (1,10.55,1,'2024-05-06 07:08:09.1234567','a','Activo','2024-05-06','07:08:09'),
                (2,0,0,'2024-01-01','b','Inactivo','2024-01-01','01:02:03'),
                (3,1,1,'2024-01-01',NULL,'Activo','2024-01-01','01:02:03')");
            await Run(Cs, "CREATE PROC pSel @pResultado bit out, @pMsg varchar(300) out, @pCodigo int out, @pTotal decimal(18,2) out, @pNuevo int out AS BEGIN select Id,Precio,Activo,Fecha,Nombre,Estado,Dia,Hora from T; set @pResultado=1; set @pMsg='ok'; set @pCodigo=7; set @pTotal=12345.67; set @pNuevo=99 END");
            await Run(Cs, "CREATE PROC pNull @pResultado bit out, @pMsg varchar(300) out AS select 1 as Id");
            await Run(Cs, "CREATE PROC pMulti AS BEGIN select Id from T; select Nombre from T END");
            await Run(Cs, "CREATE PROC pCodigoCli @pCodigoCliente int, @pCodigoBarras varchar(20) out AS set @pCodigoBarras='ABC'");
            await Run(Cs, "CREATE PROC pNoRows @pResultado bit out AS BEGIN select * from T where 1=0; set @pResultado=1 END");
            await Run(Cs, "CREATE PROC pEcho @n int, @s nvarchar(50), @d decimal(18,4), @pDec decimal(18,4) out AS BEGIN select @n n,@s s,@d d; set @pDec=@d*2 END");
            await Run(Cs, "CREATE PROC pDt @d datetime2(7), @o datetimeoffset(7), @dOut datetime2(7) out, @oOut datetimeoffset(7) out AS BEGIN select @d as D, @o as O; set @dOut=@d; set @oOut=@o END");
            await Run(Cs, "CREATE TABLE Tx(Id int primary key, Nombre varchar(20))");
            await Run(Cs, "CREATE PROC pTxIns @id int, @n varchar(20), @pResultado bit out AS BEGIN INSERT Tx VALUES(@id,@n); set @pResultado=1 END");
            await Run(Cs, "CREATE PROC pScalar @ok bit, @pResultado bit out, @pMsg varchar(300) out, @pCodigo int out AS BEGIN set @pResultado=@ok; set @pMsg=CASE WHEN @ok=1 THEN 'bien' ELSE 'no se pudo' END; set @pCodigo=CASE WHEN @ok=1 THEN 0 ELSE 55 END; select 42 END");
            Available = true;
        }
        catch (Exception ex)
        {
            SkipReason = "SQL Server no disponible: " + ex.Message;
        }
    }

    public async Task DisposeAsync()
    {
        if (!Available) return;
        try { await Run(Base + "Initial Catalog=master", $"ALTER DATABASE {DbName} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {DbName}"); }
        catch { /* limpieza best-effort */ }
    }

    public void RequireDb() => Skip.IfNot(Available, SkipReason);
}

[CollectionDefinition("db")]
public class DbCollection : ICollectionFixture<DbFixture> { }
