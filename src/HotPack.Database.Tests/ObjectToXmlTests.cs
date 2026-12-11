using System.Collections.ObjectModel;
using System.Xml.Linq;
using System.Xml.Serialization;

namespace HotPack.Database.Tests;

public enum Color { Rojo, Verde }
public class Dir { public string Calle { get; set; } = "Main"; public int Num { get; set; } = 5; }
public class Linea { public int Id { get; set; } public string? Nombre { get; set; } }

public class Persona
{
    public int Id { get; set; } = 1;
    public string Nombre { get; set; } = "Ana";
    public string? Nulo { get; set; }
    public int? NumNulo { get; set; }
    public int? NumVal { get; set; } = 7;
    public DateTime Fecha { get; set; } = new(2024, 5, 6, 7, 8, 9);
    public DateTime? FechaN { get; set; } = new(2024, 5, 6, 7, 8, 9);
    public Color Color { get; set; } = Color.Verde;
    public decimal Precio { get; set; } = 10.5m;
    public Dir Casa { get; set; } = new() { Calle = "A" };
    public Dir Trabajo { get; set; } = new() { Calle = "B" };
    public Dir? Sin { get; set; }
    public List<Linea> Lineas { get; set; } = [new Linea { Id = 1, Nombre = "x" }];
    [XmlIgnore] public string Oculto { get; set; } = "no";
}

public class ConBytes { public byte[] Foto { get; set; } = [1, 2, 3]; public List<byte> Otra { get; set; } = [1, 2, 3]; }
public class ConColecciones
{
    public int[] Nums { get; set; } = [1, 2];
    public IList<Linea> IList { get; set; } = new List<Linea> { new() { Id = 1 } };
    public ObservableCollection<Linea> Obs { get; set; } = [new Linea { Id = 2 }];
    public HashSet<string> Set { get; set; } = ["a"];
    public Dictionary<string, int> Dic { get; set; } = new() { ["k"] = 1 };
}
public class Nodo { public string N { get; set; } = "x"; public Nodo? Hijo { get; set; } }
public class Raros
{
    public int this[int i] => i;                 // indexador
    public static string Estatica { get; set; } = "s";
    public string SoloEscritura { set { } }
    public string Control { get; set; } = "a\u0001b";
    public Type Tipo { get; set; } = typeof(string);
    public string Ok { get; set; } = "ok";
}

public class ObjectToXmlTests
{
    private static XElement X(object o, ObjectPropertiesAs m = ObjectPropertiesAs.Attributes) => XElement.Parse(o.ToXml(m));

    [Fact]
    public void Atributos_nombres_camelCase_formato_de_fecha_y_nulos_omitidos()
    {
        var x = X(new Persona());
        Assert.Equal("Persona", x.Name.LocalName);
        Assert.Equal("Ana", (string?)x.Attribute("nombre"));
        Assert.Equal("20240506 07:08:09", (string?)x.Attribute("fecha"));
        Assert.Equal("20240506 07:08:09", (string?)x.Attribute("fechaN"));   // DateTime? con el mismo formato
        Assert.Equal("Verde", (string?)x.Attribute("color"));
        Assert.Equal("10.5", (string?)x.Attribute("precio"));
        Assert.Equal("7", (string?)x.Attribute("numVal"));
        Assert.Null(x.Attribute("nulo"));                                    // null = ausente
        Assert.Null(x.Attribute("numNulo"));
        Assert.Null(x.Attribute("oculto"));                                  // [XmlIgnore]
    }

    [Fact]
    public void Anidados_con_nombre_de_propiedad_y_listas()
    {
        var x = X(new Persona());
        Assert.Equal("A", (string?)x.Element("Casa")!.Attribute("calle"));
        Assert.Equal("B", (string?)x.Element("Trabajo")!.Attribute("calle"));   // mismo tipo, distinguibles
        Assert.Empty(x.Element("Sin")!.Attributes());                            // objeto null: elemento vacío
        Assert.Equal("x", (string?)x.Element("Lineas")!.Element("Linea")!.Attribute("nombre"));
    }

    [Fact]
    public void Modo_elementos_incluye_anidados_y_no_falla_con_nulos()
    {
        var x = X(new Persona(), ObjectPropertiesAs.Elements);
        Assert.Equal("Ana", (string?)x.Element("Nombre"));
        Assert.Null(x.Element("Nulo"));                                          // antes lanzaba ArgumentNullException
        Assert.Equal("A", (string?)x.Element("Casa")!.Element("Calle"));         // anidado también como elementos
        Assert.Equal("x", (string?)x.Element("Lineas")!.Element("Linea")!.Element("Nombre"));
    }

    [Fact]
    public void Bytes_en_base64_sea_arreglo_o_lista()
    {
        var x = X(new ConBytes());
        Assert.Equal("AQID", (string?)x.Element("Foto")!.Attribute("base64String"));
        Assert.Equal("AQID", (string?)x.Element("Otra")!.Attribute("base64String"));   // antes: InvalidCastException

        var e = X(new ConBytes(), ObjectPropertiesAs.Elements);
        Assert.Equal("AQID", (string?)e.Element("Foto")!.Element("base64String"));
    }

    [Fact]
    public void Cualquier_coleccion_y_diccionarios()
    {
        var x = X(new ConColecciones());                                          // antes: StackOverflow (arreglos) o excepción
        Assert.Equal(2, x.Element("Nums")!.Elements("Int32").Count());
        Assert.Equal("1", (string?)x.Element("IList")!.Element("Linea")!.Attribute("id"));
        Assert.Equal("2", (string?)x.Element("Obs")!.Element("Linea")!.Attribute("id"));
        Assert.Equal("a", (string?)x.Element("Set")!.Element("String")!.Attribute("value"));
        var item = x.Element("Dic")!.Element("Item")!;
        Assert.Equal("k", (string?)item.Attribute("key"));
        Assert.Equal("1", (string?)item.Attribute("value"));
    }

    [Fact]
    public void Referencia_circular_lanza_excepcion_en_vez_de_StackOverflow()
    {
        var n = new Nodo(); n.Hijo = n;
        var ex = Assert.Throws<Exception>(() => n.ToXml());
        Assert.IsType<InvalidOperationException>(ex.InnerException);
        Assert.Contains("circular", ex.InnerException!.Message);
    }

    [Fact]
    public void Indexadores_estaticas_solo_escritura_caracteres_de_control_y_Type()
    {
        var x = X(new Raros());
        Assert.Equal("ok", (string?)x.Attribute("ok"));
        Assert.Equal("ab", (string?)x.Attribute("control"));                      // \u0001 descartado
        Assert.Null(x.Attribute("estatica"));
        Assert.Null(x.Element("Tipo"));
        Assert.Null(x.Attribute("tipo"));
    }

    [Fact]
    public void Valores_simples_en_raiz_y_listas_de_simples()
    {
        Assert.Equal("5", (string?)X(5).Attribute("value"));
        Assert.Equal("Rojo", (string?)X(Color.Rojo).Attribute("value"));          // antes: <Color /> sin datos
        Assert.Equal(Guid.Empty.ToString(), (string?)X(Guid.Empty).Attribute("value"));
        Assert.Equal("2024-05-06T07:08:09Z", (string?)X(new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.Zero)).Attribute("value"));

        var l = X(new List<Color> { Color.Rojo, Color.Verde });
        Assert.Equal("List", l.Name.LocalName);                                   // antes: List_x0060_1
        Assert.Equal(["Rojo", "Verde"], l.Elements("Color").Select(e => (string?)e.Attribute("value")));
    }

    [Fact]
    public void Lista_con_elementos_null_los_omite()
    {
        var x = X(new List<Linea?> { new() { Id = 1 }, null });
        Assert.Single(x.Elements("Linea"));
    }

    [Fact]
    public void Nombre_raiz_personalizado_y_null()
    {
        Assert.Equal("Cliente", XElement.Parse(new Persona().ToXml("Cliente")).Name.LocalName);
        Assert.Equal("", ((object?)null)!.ToXml());
    }

    [Fact]
    public void Fechas_con_formato_invariante_sin_importar_la_cultura()
    {
        var anterior = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("fi-FI");   // separador de hora "."
            Assert.Equal("20240506 07:08:09", (string?)X(new Persona()).Attribute("fecha"));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = anterior; }
    }
}
