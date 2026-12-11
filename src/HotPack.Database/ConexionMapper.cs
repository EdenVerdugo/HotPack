using HotPack.Classes;
using System.Data;
using System.Data.Common;
using System.Reflection;

namespace HotPack.Database
{
    // Mapeo fila -> objeto y lectura de parámetros OUTPUT, compartido por Conexion, ConexionMultipleReader y ConexionOdbc.
    internal static class ConexionMapper
    {
        // System.Data.Odbc no soporta algunos tipos de SQL Server (p.ej. `time`: "Unknown SQL type - SS_TIME_EX"):
        // en ese caso se lee como texto y ConexionConversion lo convierte al tipo destino.
        internal static bool IsNull(DbDataReader r, int i)
        {
            try { return r.IsDBNull(i); }
            catch (ArgumentException) when (r is System.Data.Odbc.OdbcDataReader) { return false; }
        }

        internal static object ReadValue(DbDataReader r, int i)
        {
            try { return r.GetValue(i); }
            catch (ArgumentException) when (r is System.Data.Odbc.OdbcDataReader) { return r.GetString(i); }
        }

        public static List<T> Map<T>(DbDataReader reader, bool firstOnly = false)
        {
            var lst = new List<T>();
            var type = typeof(T);

            if (ConexionConversion.EsSimple(type))
            {
                while (reader.Read())
                {
                    T obj = default!;
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        if (IsNull(reader, i)) continue;
                        obj = (T)ConexionConversion.Convertir(ReadValue(reader, i), type)!;
                    }
                    lst.Add(obj);
                    if (firstOnly) break;
                }
                return lst;
            }

            if (!type.IsValueType && type.GetConstructor(Type.EmptyTypes) == null)
                throw new InvalidOperationException($"El tipo '{type.Name}' necesita un constructor sin parámetros para mapear resultados.");

            // se resuelve una sola vez por recordset: columna -> setters de campos/propiedades
            var members = new List<(string Name, Type Type, Action<object, object?> Set)>();
            foreach (var f in type.GetFields(BindingFlags.Public | BindingFlags.Instance).Where(f => !f.IsLiteral))
                members.Add((f.GetCustomAttribute<ConexionColumnAttribute>()?.Name ?? f.Name, f.FieldType, f.SetValue));
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite && p.GetIndexParameters().Length == 0))
                members.Add((p.GetCustomAttribute<ConexionColumnAttribute>()?.Name ?? p.Name, p.PropertyType, (o, v) => p.SetValue(o, v)));

            var cols = new (Type Type, Action<object, object?> Set)[reader.FieldCount][];
            var names = new string[reader.FieldCount];
            for (int i = 0; i < cols.Length; i++)
            {
                names[i] = reader.GetName(i);
                cols[i] = members.Where(m => string.Equals(m.Name, names[i], StringComparison.OrdinalIgnoreCase))
                                 .Select(m => (m.Type, m.Set)).ToArray();
            }

            string? current = null;
            try
            {
                while (reader.Read())
                {
                    object obj = Activator.CreateInstance<T>()!;   // boxed: también funciona con struct
                    for (int i = 0; i < cols.Length; i++)
                    {
                        if (cols[i].Length == 0) continue;
                        current = names[i];
                        if (IsNull(reader, i)) continue;
                        var value = ReadValue(reader, i);
                        foreach (var (t, set) in cols[i])
                            set(obj, ConexionConversion.Convertir(value, t));
                    }
                    lst.Add((T)obj);
                    if (firstOnly) break;
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"Falló al serializar la columna '{current}'.\n{ex.Message}", ex);
            }

            return lst;
        }

        static readonly string[] resultsNames = { "result", "presult", "resultado", "presultado" };
        static readonly string[] msgNames = { "msg", "pmsg", "message", "pmessage", "mensaje", "pmensaje" };
        static readonly string[] codeNames = { "codigo", "pcodigo", "code", "pcode" };

        // Solo se consideran parámetros OUTPUT: un input llamado p.ej. "pCodigoCliente" no es el código de resultado.
        // Prioridad: nombre exacto (pResultado) y luego "contiene". Los que tienen BagAlias son datos del
        // llamador (van al Bag), no el resultado del SP. Solo OUTPUT/InputOutput/ReturnValue.
        private static ConexionParameter? Find(ConexionParameters p, string[] names)
        {
            var candidatos = p.GetParameters().Where(x => x.Direction != ParameterDirection.Input && string.IsNullOrWhiteSpace(x.BagAlias)).ToList();
            string Nombre(ConexionParameter x) => x.Name.TrimStart('@');

            return candidatos.FirstOrDefault(x => names.Any(n => Nombre(x).Equals(n, StringComparison.OrdinalIgnoreCase)))
                ?? candidatos.FirstOrDefault(x => names.Any(n => Nombre(x).Contains(n, StringComparison.OrdinalIgnoreCase)));
        }

        // Un OUTPUT que no se pueda convertir (p.ej. 'pCodigoBarras' varchar) no es el código: se ignora.
        private static bool TryGet<T>(ConexionParameters p, ConexionParameter x, out T? value)
        {
            value = default;
            if (x.Value is null or DBNull) return false;
            try { value = p.Get<T>(x.Name); return true; }
            catch (InvalidCastException) { return false; }
        }

        public static Result BuildResult(ConexionParameters? parameters)
        {
            var result = new Result(true, "the query has been executed correctly");
            if (parameters is null) return result;

            // OUTPUT en NULL (el SP no lo asignó) no lanza: Value=false, Message/Code conservan el default
            var r = Find(parameters, resultsNames);
            if (r != null) result.Value = TryGet<bool>(parameters, r, out var v) && v;

            var m = Find(parameters, msgNames);
            if (m != null && TryGet<string>(parameters, m, out var msg) && msg != null) result.Message = msg;

            var c = Find(parameters, codeNames);
            if (c != null && TryGet<int>(parameters, c, out var code)) result.Code = code;

            // OUTPUT con BagAlias -> Bag
            var special = new[] { r, m, c };
            foreach (var p in parameters.GetParameters())
                if (p.Direction is ParameterDirection.Output or ParameterDirection.InputOutput && !string.IsNullOrWhiteSpace(p.BagAlias) && !special.Contains(p))
                    result.Bag[p.BagAlias!] = p.Value is null or DBNull ? "" : p.Value;

            return result;
        }
    }
}
