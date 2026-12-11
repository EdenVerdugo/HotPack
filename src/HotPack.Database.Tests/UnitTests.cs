using HotPack.App;
using HotPack.Classes;
using HotPack.Utilities;
using System.Data;

namespace HotPack.Database.Tests;

/// <summary>Pruebas que no necesitan base de datos.</summary>
public class ConversionTests
{
    public enum Color { Rojo, Verde }

    [Fact] public void Int_a_decimal() => Assert.Equal(5m, ConexionConversion.Convertir(5, typeof(decimal)));
    [Fact] public void Bit_a_int() => Assert.Equal(1, ConexionConversion.Convertir(true, typeof(int)));
    [Fact] public void Anulable() => Assert.Equal(5, ConexionConversion.Convertir(5, typeof(int?)));
    [Fact] public void Enum_desde_texto_y_numero()
    {
        Assert.Equal(Color.Verde, ConexionConversion.Convertir("verde", typeof(Color)));
        Assert.Equal(Color.Verde, ConexionConversion.Convertir(1, typeof(Color)));
    }
    [Fact] public void Fechas()
    {
        var d = new DateTime(2024, 5, 6, 7, 8, 9);
        Assert.Equal(new DateOnly(2024, 5, 6), ConexionConversion.Convertir(d, typeof(DateOnly)));
        Assert.Equal(new TimeOnly(7, 8, 9), ConexionConversion.Convertir(new TimeSpan(7, 8, 9), typeof(TimeOnly)));
        Assert.Equal(new DateTimeOffset(d), ConexionConversion.Convertir(d, typeof(DateTimeOffset)));
    }
    [Fact] public void Guid_y_string()
    {
        var g = Guid.NewGuid();
        Assert.Equal(g, ConexionConversion.Convertir(g.ToString(), typeof(Guid)));
        Assert.Equal("5", ConexionConversion.Convertir(5, typeof(string)));
    }
    [Fact] public void Scalar_null_es_default() => Assert.Null(ConexionConversion.ConvertirScalar<int?>(DBNull.Value));
    [Theory]
    [InlineData(typeof(int), true)] [InlineData(typeof(int?), true)] [InlineData(typeof(DateTime), true)]
    [InlineData(typeof(Guid), true)] [InlineData(typeof(byte[]), true)] [InlineData(typeof(Color), true)]
    [InlineData(typeof(Fila), false)] [InlineData(typeof(FilaStruct), false)]
    public void EsSimple(Type t, bool esperado) => Assert.Equal(esperado, ConexionConversion.EsSimple(t));
}

public class ResultadoDeParametrosTests
{
    [Fact]
    public void Output_NULL_no_lanza()
    {
        var p = new ConexionParameters().AddOutput("pResultado", ConexionDbType.Bit).AddOutput("pMsg", ConexionDbType.VarChar);
        var r = ConexionMapper.BuildResult(p);
        Assert.False(r.Value);
        Assert.Equal("the query has been executed correctly", r.Message);
    }

    [Fact]
    public void Valores_de_outputs()
    {
        var p = new ConexionParameters().AddOutput("pResultado", ConexionDbType.Bit).AddOutput("pMsg", ConexionDbType.VarChar).AddOutput("pCodigo", ConexionDbType.Int);
        var l = p.GetParameters();
        l[0].Value = true; l[1].Value = "listo"; l[2].Value = 3;
        var r = ConexionMapper.BuildResult(p);
        Assert.True(r.Value); Assert.Equal("listo", r.Message); Assert.Equal(3, r.Code);
    }

    [Fact]
    public void Inputs_se_ignoran_y_nombre_exacto_gana_sobre_contiene()
    {
        var p = new ConexionParameters()
            .Add("pCodigoCliente", ConexionDbType.Int, 9)                  // input: no es el código
            .AddOutput("pCodigoBarras", ConexionDbType.VarChar)            // contiene "codigo" pero no es entero
            .AddOutput("pCodigo", ConexionDbType.Int);                     // exacto
        p.GetParameters()[1].Value = "ABC"; p.GetParameters()[2].Value = 4;
        Assert.Equal(4, ConexionMapper.BuildResult(p).Code);
    }

    [Fact]
    public void Solo_los_outputs_con_alias_van_al_Bag()
    {
        var p = new ConexionParameters().AddOutput("pA", ConexionDbType.Int, "a").AddOutput("pB", ConexionDbType.Int);
        p.GetParameters()[0].Value = 1; p.GetParameters()[1].Value = 2;
        var r = ConexionMapper.BuildResult(p);
        Assert.Equal(1, r.Bag["a"]);
        Assert.Single(r.Bag);
    }

    [Fact]
    public void Builder_copia_alias_precision_y_escala()
    {
        var b = new ConexionParametersBuilder();
        b.AddDefaultParam(new ConexionParameters().AddOutput("pX", ConexionDbType.Decimal, 18, 4, "x"));
        var copia = b.CreateDefault().GetParameters()[0];
        Assert.Equal("x", copia.BagAlias); Assert.Equal(18, copia.Precision); Assert.Equal(4, copia.Scale);
    }

    [Fact]
    public void Get_null_devuelve_default()
    {
        var p = new ConexionParameters().AddOutput("pX", ConexionDbType.Int);
        Assert.Equal(0, p.Get<int>("pX"));
    }
}

public class CastableTests
{
    [Fact] public void Entero_desde_decimal_sin_fraccion() => Assert.Equal(5, new Castable(5.00m).ToInt32());
    [Fact] public void Entero_con_fraccion_falla() => Assert.Throws<Exception>(() => new Castable(5.5m).ToInt32());
    [Fact] public void ToDateTime_conserva_fraccion()
    {
        var d = new DateTime(2024, 1, 1).AddTicks(1234567);
        Assert.Equal(d, new Castable(d).ToDateTime());
    }
    [Fact] public void ToDateTime_invalido_lanza() => Assert.Throws<Exception>(() => new Castable("xx").ToDateTime());
    [Fact] public void TryBoolean_no_llama_onError_si_parsea()
    {
        var llamado = false;
        Assert.True(new Castable("True").TryBoolean(_ => { llamado = true; return false; }));
        Assert.False(llamado);
        Assert.True(new Castable("zz").TryBoolean(_ => true));
    }
    [Fact] public void ToBoolean_acepta_1_y_0()
    {
        Assert.True(new Castable("1").ToBoolean());
        Assert.False(new Castable(false).ToBoolean());
    }
    [Fact] public void TryInt32_usa_onError() => Assert.Equal(-1, new Castable("abc").TryInt32(_ => -1));
}

public class ResultTests
{
    [Fact]
    public void Map_Cast_y_ctor_conservan_Bag_y_Code()
    {
        var r = Result<int>.Create(true, "ok", 5);
        r.Code = 9; r.Bag["k"] = "v";

        var m = r.Map(x => x * 2);
        Assert.Equal(10, m.Data); Assert.Equal(9, m.Code); Assert.Equal("v", m.Bag["k"]);

        var c = r.Cast<string>("s");
        Assert.Equal("v", c.Bag["k"]);

        var l = new ResultList<int>(new Result(true, "m") { Code = 9 }) { Data = [1] };
        Assert.Equal(9, l.Code);
    }

    [Fact] public void Create_generico_devuelve_Result_T() => Assert.IsType<Result<string>>(Result<string>.Create(true, "x", "d"));
}

public class EncrypterTests
{
    [Theory]
    [InlineData("Hola ñ 123")] [InlineData("")] [InlineData("Información confidencial áéíóú")]
    public void Ida_y_vuelta(string texto)
    {
        var e = new Encrypter("llave");
        Assert.Equal(texto, e.Decrypt(e.Encrypt(texto)));
    }

    [Fact] public void Llave_vacia_lanza() => Assert.Throws<ArgumentException>(() => new Encrypter("").Encrypt("x"));
}

public class AppConfigurationTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), "hp_" + Guid.NewGuid() + ".xml");
    private readonly Encrypter enc = new("k");
    public void Dispose() { if (File.Exists(path)) File.Delete(path); }

    [Fact]
    public void Cadena_creada_por_defecto_se_lee_igual_con_decrypt()
    {
        var cfg = new AppConfiguration(path, enc);
        Assert.Equal("srv=1", cfg.ConnectionString("x", true, true, "srv=1"));
        Assert.Equal("srv=1", cfg.ConnectionString("x", true));
        Assert.NotEqual("srv=1", cfg.ConnectionString("x"));      // en disco está cifrada
    }

    [Fact]
    public void Update_cifra_y_comentario_se_actualiza()
    {
        var cfg = new AppConfiguration(path, enc);
        cfg.Create(AppConfigurationType.Parameter, "p", "1", false);
        cfg.Update(AppConfigurationType.Parameter, "p", "2", true, "nota");
        cfg.Update(AppConfigurationType.Parameter, "p", "3", true, "nota2");     // el comentario previo ya existe
        Assert.Equal("3", cfg.ListAll(AppConfigurationType.Parameter, true)[0].Value!.ToString());
        Assert.Throws<Exception>(() => cfg.Update(AppConfigurationType.Parameter, "no-existe", "1", false));
    }

    [Fact]
    public void TryParameter_crea_solo_cuando_no_existe()
    {
        var cfg = new AppConfiguration(path, enc);
        Assert.Equal(30, cfg.TryParameter("Timeout", false, () => new Castable("30")).ToInt32());
        Assert.Equal(30, cfg.TryParameter("Timeout", false, () => new Castable("99")).ToInt32());
    }
}
