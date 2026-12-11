using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Globalization;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;

namespace System
{
    public static class ObjectExtensions
    {
        private class Utf8StringWriter : StringWriter
        {
            public override Encoding Encoding => Encoding.UTF8;
        }

        public static string SerializeToXml(this object obj)
        {
            var type = obj.GetType();

            string xml = "";
            var serializer = new XmlSerializer(type);

            using (StringWriter writer = new Utf8StringWriter())
            {
                serializer.Serialize(writer, obj);
                xml = writer.ToString();
            }

            return System.Text.RegularExpressions.Regex.Replace(xml, @"^<\?xml[^>]*\?>\s*", "");
        }

        public static T? Clone<T>(this object obj)
        {
            T? copy = default(T);
            try
            {
                copy = Activator.CreateInstance<T>();

                foreach (var prop in copy?.GetType().GetProperties() ?? [])
                {
                    prop.SetValue(copy, obj!.GetType()!.GetProperty(prop.Name)?.GetValue(obj, null), null);
                }

                foreach (var field in copy?.GetType().GetFields() ?? [])
                {
                    field.SetValue(copy, obj.GetType()!.GetField(field.Name)?.GetValue(obj));
                }

            }
            catch { }

            return copy;
        }
        public static string ToXml(this object obj)
        {
            return ToXml(obj, string.Empty, ObjectPropertiesAs.Attributes);
        }
        public static string ToXml(this object obj, ObjectPropertiesAs propertiesAs)
        {
            return ToXml(obj, string.Empty, propertiesAs);
        }
        public static string ToXml(this object obj, string rootName)
        {
            return ToXml(obj, rootName, ObjectPropertiesAs.Attributes);
        }
        /// <summary>
        /// Serializa el objeto a XML. Atributos (por defecto) o elementos según <paramref name="propertiesAs"/>.
        /// Reglas: propiedades públicas de instancia legibles y sin [XmlIgnore]; valores null se omiten (objetos y listas
        /// null salen como elemento vacío); los objetos anidados salen con el nombre de la propiedad y el mismo modo;
        /// byte[]/List&lt;byte&gt; en base64; cualquier colección (arreglos, IList, ObservableCollection, HashSet…) como
        /// elemento con sus items; diccionarios como items key/value; las referencias circulares lanzan excepción.
        /// </summary>
        public static string ToXml(this object obj, string rootName, ObjectPropertiesAs propertiesAs)
        {
            try
            {
                if (obj is null) return string.Empty;

                return ObjectXml.Build(obj, rootName, propertiesAs, new HashSet<object>(ReferenceEqualityComparer.Instance)).ToString();
            }
            catch (Exception ex)
            {
                throw new Exception("No se puede serializar el objeto, vea la excepcion interna para mas información.\n\nExcepcion: " + ex.Message, ex);
            }
        }

        private static class ObjectXml
        {
            private const string DateFormat = "yyyyMMdd HH:mm:ss";
            private const int MaxDepth = 64;

            public static XElement Build(object obj, string? name, ObjectPropertiesAs mode, HashSet<object> path)
            {
                var tipo = obj.GetType();
                var e = new XElement(Encode(string.IsNullOrEmpty(name) ? TypeName(tipo) : name));

                // valor simple (int, string, decimal, DateTime, enum, Guid...): <Tipo value="..."/> o <Tipo><value>..</value></Tipo>
                if (IsScalar(tipo))
                {
                    if (mode == ObjectPropertiesAs.Attributes) e.SetAttributeValue("value", Format(obj));
                    else e.Add(new XElement("value", Format(obj)));

                    return e;
                }

                // referencias circulares / grafos demasiado profundos
                var rastrear = !tipo.IsValueType;
                if (rastrear && !path.Add(obj)) throw new InvalidOperationException($"Referencia circular detectada en '{e.Name.LocalName}'.");
                if (path.Count > MaxDepth) throw new InvalidOperationException($"El objeto supera la profundidad máxima de {MaxDepth} niveles en '{e.Name.LocalName}'.");

                try
                {
                    if (IsBytes(obj)) AddBytes(e, obj, mode);
                    else if (obj is IDictionary dic) AddDictionary(e, dic, mode, path);
                    else if (obj is IEnumerable items) AddItems(e, items, mode, path);
                    else AddProperties(e, obj, tipo, mode, path);
                }
                finally
                {
                    if (rastrear) path.Remove(obj);
                }

                return e;
            }

            private static void AddProperties(XElement e, object obj, Type tipo, ObjectPropertiesAs mode, HashSet<object> path)
            {
                foreach (var prop in tipo.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (prop.GetMethod?.IsPublic != true || prop.GetIndexParameters().Length > 0) continue;
                    if (prop.IsDefined(typeof(XmlIgnoreAttribute), true) || IsNotSerializable(prop.PropertyType)) continue;

                    var valor = prop.GetValue(obj, null);
                    var nombre = Encode(prop.Name);

                    // valor simple: atributo (nombre en camelCase) o elemento
                    if (IsScalar(prop.PropertyType))
                    {
                        if (valor is null) continue;   // null = ausente (en un SP: value() devuelve NULL)

                        if (mode == ObjectPropertiesAs.Attributes) e.SetAttributeValue(Encode(prop.Name.ToCamelCase()), Format(valor));
                        else e.Add(new XElement(nombre, Format(valor)));
                    }
                    else if (valor is null)
                    {
                        e.Add(new XElement(nombre));   // objeto o lista null: elemento vacío
                    }
                    else if (IsBytes(valor))
                    {
                        var el = new XElement(nombre);
                        AddBytes(el, valor, mode);
                        e.Add(el);
                    }
                    else if (valor is IEnumerable items && valor is not IDictionary)
                    {
                        var el = new XElement(nombre);
                        Track(valor, nombre, path, () => AddItems(el, items, mode, path));
                        e.Add(el);
                    }
                    else
                    {
                        e.Add(Build(valor, prop.Name, mode, path));   // objeto o diccionario anidado: nombre de la propiedad
                    }
                }
            }

            private static void Track(object valor, string nombre, HashSet<object> path, Action action)
            {
                if (valor.GetType().IsValueType) { action(); return; }
                if (!path.Add(valor)) throw new InvalidOperationException($"Referencia circular detectada en '{nombre}'.");
                try { action(); } finally { path.Remove(valor); }
            }

            private static void AddItems(XElement e, IEnumerable items, ObjectPropertiesAs mode, HashSet<object> path)
            {
                foreach (var item in items)
                {
                    if (item is not null) e.Add(Build(item, null, mode, path));   // cada item con el nombre de su tipo
                }
            }

            private static void AddDictionary(XElement e, IDictionary dic, ObjectPropertiesAs mode, HashSet<object> path)
            {
                foreach (DictionaryEntry kv in dic)
                {
                    var item = new XElement("Item");
                    item.SetAttributeValue("key", kv.Key is null ? "" : Format(kv.Key));

                    if (kv.Value is null) { }
                    else if (IsScalar(kv.Value.GetType())) item.SetAttributeValue("value", Format(kv.Value));
                    else item.Add(Build(kv.Value, null, mode, path));

                    e.Add(item);
                }
            }

            private static void AddBytes(XElement e, object bytes, ObjectPropertiesAs mode)
            {
                var base64 = Convert.ToBase64String(bytes is byte[] a ? a : ((IEnumerable<byte>)bytes).ToArray());

                if (mode == ObjectPropertiesAs.Attributes) e.SetAttributeValue("base64String", base64);
                else e.Add(new XElement("base64String", base64));
            }

            private static bool IsBytes(object o) => o is byte[] || o is IEnumerable<byte>;

            private static bool IsScalar(Type t)
            {
                t = Nullable.GetUnderlyingType(t) ?? t;
                return t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || t == typeof(DateTime)
                    || t == typeof(DateTimeOffset) || t == typeof(TimeSpan) || t == typeof(Guid)
                    || t == typeof(DateOnly) || t == typeof(TimeOnly) || t == typeof(Uri);
            }

            // Propiedades que arrastrarían medio runtime al XML (Type.Assembly.Modules...).
            private static bool IsNotSerializable(Type t) =>
                typeof(Type).IsAssignableFrom(t) || typeof(MemberInfo).IsAssignableFrom(t) || typeof(Assembly).IsAssignableFrom(t)
                || typeof(Delegate).IsAssignableFrom(t) || typeof(Stream).IsAssignableFrom(t);

            private static string Format(object v) => v switch
            {
                string s => Sanitize(s),
                DateTime d => d.ToString(DateFormat, CultureInfo.InvariantCulture),
                bool b => XmlConvert.ToString(b),
                float f => XmlConvert.ToString(f),
                double d => XmlConvert.ToString(d),
                decimal m => XmlConvert.ToString(m),
                DateTimeOffset o => XmlConvert.ToString(o),
                TimeSpan t => XmlConvert.ToString(t),
                DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                TimeOnly t => t.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                Enum en => en.ToString(),
                IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
                _ => Sanitize(v.ToString() ?? "")
            };

            // XML 1.0 no admite caracteres de control (p. ej. \u0001): se descartan en lugar de fallar.
            private static string Sanitize(string s)
            {
                if (s.All(c => XmlConvert.IsXmlChar(c))) return s;

                var sb = new StringBuilder(s.Length);
                for (int i = 0; i < s.Length; i++)
                {
                    if (XmlConvert.IsXmlChar(s[i])) sb.Append(s[i]);
                    else if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && XmlConvert.IsXmlSurrogatePair(s[i + 1], s[i])) sb.Append(s[i]).Append(s[++i]);
                }
                return sb.ToString();
            }

            private static string TypeName(Type t)
            {
                if (t.IsArray) return "ArrayOf" + TypeName(t.GetElementType()!);

                var n = t.Name;
                var i = n.IndexOf('`');
                return i > 0 ? n[..i] : n;   // List`1 -> List
            }

            private static string Encode(string name) => XmlConvert.EncodeName(name);
        }
    }

    public enum ObjectPropertiesAs
    {
        Attributes,
        Elements
    }    
}
