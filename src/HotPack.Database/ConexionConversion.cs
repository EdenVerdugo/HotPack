using System.Globalization;

namespace HotPack.Database
{
    // Conversión del valor de una columna al tipo de la propiedad/campo destino al mapear
    // resultados (Conexion y ConexionOdbc). Sin esto, SetValue exige el tipo exacto: una columna
    // INT en una propiedad decimal, BIT en int, MONEY en double o INT en una propiedad int? truena.
    public static class ConexionConversion
    {
        // Tipos que se leen de la primera columna con valor en vez de mapear propiedades.
        public static bool EsSimple(Type t)
        {
            t = Nullable.GetUnderlyingType(t) ?? t;
            return t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || t == typeof(DateTime)
                || t == typeof(DateTimeOffset) || t == typeof(TimeSpan) || t == typeof(Guid) || t == typeof(byte[]);
        }

        // Valor de un ExecuteScalar: null/DBNull -> default(T); admite T anulable.
        public static T? ConvertirScalar<T>(object? valor) =>
            valor is null or DBNull ? default : (T?)Convertir(valor, typeof(T));

        public static object? Convertir(object valor, Type destino)
        {
            if (destino.IsInstanceOfType(valor)) return valor;

            var tipo = Nullable.GetUnderlyingType(destino) ?? destino;
            if (tipo.IsInstanceOfType(valor)) return valor;

            // enum desde texto ("Activo") o desde número
            if (tipo.IsEnum)
                return valor is string txt
                    ? Enum.Parse(tipo, txt.Trim(), true)
                    : Enum.ToObject(tipo, Convert.ChangeType(valor, Enum.GetUnderlyingType(tipo), CultureInfo.InvariantCulture));
            if (tipo == typeof(TimeSpan) && valor is string tsTxt) return TimeSpan.Parse(tsTxt, CultureInfo.InvariantCulture);
            if (tipo == typeof(DateOnly)) return DateOnly.FromDateTime(Convert.ToDateTime(valor, CultureInfo.InvariantCulture));
            if (tipo == typeof(TimeOnly)) return valor is TimeSpan ts ? TimeOnly.FromTimeSpan(ts) : TimeOnly.FromDateTime(Convert.ToDateTime(valor, CultureInfo.InvariantCulture));
            if (tipo == typeof(DateTimeOffset) && valor is string dtoTxt) return DateTimeOffset.Parse(dtoTxt, CultureInfo.InvariantCulture);
            if (tipo == typeof(DateTimeOffset)) return new DateTimeOffset(Convert.ToDateTime(valor, CultureInfo.InvariantCulture));
            if (tipo == typeof(DateTime) && valor is DateTimeOffset dto) return dto.DateTime;
            if (tipo == typeof(Guid)) return Guid.Parse(Convert.ToString(valor, CultureInfo.InvariantCulture)!);
            if (tipo == typeof(string)) return Convert.ToString(valor, CultureInfo.InvariantCulture);

            return Convert.ChangeType(valor, tipo, CultureInfo.InvariantCulture);
        }
    }
}
