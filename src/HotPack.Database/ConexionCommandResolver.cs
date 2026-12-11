using System.Data;
using System.Text.RegularExpressions;

namespace HotPack.Database
{
    // Decide si `query` es un stored procedure o texto SQL cuando el llamador no indica el CommandType.
    internal static partial class ConexionCommandResolver
    {
        // Un nombre (con o sin corchetes, hasta 4 partes: servidor.base.esquema.objeto) = stored procedure.
        // Cualquier otra cosa (select ..., exec sp @a=1, insert ...) = texto.
        [GeneratedRegex(@"^\s*(\[[^\]]+\]|[\w#@$]+)(\s*\.\s*(\[[^\]]+\]|[\w#@$]+)){0,3}\s*$")]
        private static partial Regex ProcName();

        public static CommandType Resolve(string query, CommandType? requested) =>
            requested ?? (ProcName().IsMatch(query) ? CommandType.StoredProcedure : CommandType.Text);
    }
}
