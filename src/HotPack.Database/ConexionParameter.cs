using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace HotPack.Database
{
    public class ConexionParameter
    {
        public string Name { get; set; } = string.Empty;
        public DbType Type { get; set; }
        public object? Value { get; set; }
        public int Size { get; set; }
        public ParameterDirection Direction { get; set; }
        public string? BagAlias { get; set; } = string.Empty;
        public byte Precision { get; set; }
        public byte Scale { get; set; }

        // Un OUTPUT decimal sin precisión/escala explícitas se trunca a 0 decimales en SqlClient/ODBC:
        // por defecto se piden (38, 6).
        internal (byte Precision, byte Scale) DecimalFacets() =>
            Direction != ParameterDirection.Input && Precision == 0 && Scale == 0
                && Type is DbType.Decimal or DbType.Currency or DbType.VarNumeric
                ? ((byte)38, (byte)6) : (Precision, Scale);
        public ConexionParameter()
        {
            Name = "";
            Type = DbType.String;
            Size = 0;
            Direction = ParameterDirection.Input;
        }

        public ConexionParameter(string name, ConexionDbType type, object value, int size = 0, ParameterDirection direction = ParameterDirection.Input, string bagAlias = "")
        {
            Name = name;
            Type = (DbType)type;
            Value = value ?? DBNull.Value;
            Size = size;
            Direction = direction;
            BagAlias = bagAlias;
        }
    }
}
