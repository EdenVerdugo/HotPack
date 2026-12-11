using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using System.Globalization;
using System.Numerics;

namespace HotPack.Classes
{
    public class Castable
    {
        public Castable(object obj)
        {
            _value = obj;
        }

        object _value { get; set; }

        public int ToInt32()
        {
            if (!TryIntegral(out int resultado))
            {
                throw ThrownException(resultado.GetType());
            }
            return resultado;
        }

        public int TryInt32(Func<Castable, int> onError)
        {
            if (_value == null) return onError(this);

            if (!TryIntegral(out int resultado))
            {
                resultado = onError(this);
            }

            return resultado;
        }

        public uint ToUint32()
        {
            if (!TryIntegral(out uint resultado))
            {
                throw ThrownException(resultado.GetType());
            }
            return resultado;
        }

        public uint TryUint32(Func<Castable, uint> onError)
        {
            if (_value == null) return onError(this);

            if (!TryIntegral(out uint resultado))
            {
                resultado = onError(this);
            }

            return resultado;
        }

        public decimal ToDecimal()
        {
            if (!decimal.TryParse(_value.ToString(), out decimal resultado))
            {
                throw ThrownException(resultado.GetType());
            }
            return resultado;
        }

        public decimal TryDecimal(Func<Castable, decimal> onError)
        {
            if (_value == null) return onError(this);

            if (!decimal.TryParse(_value.ToString(), out decimal resultado))
            {
                resultado = onError(this);
            }

            return resultado;
        }

        public float ToSingle()
        {
            if (!float.TryParse(_value.ToString(), out float resultado))
            {
                throw ThrownException(resultado.GetType());
            }
            return resultado;
        }

        public float TrySingle(Func<Castable, float> onError)
        {
            if (_value == null) return onError(this);

            if (!float.TryParse(_value.ToString(), out float resultado))
            {
                resultado = onError(this);
            }
            return resultado;
        }

        public double ToDouble()
        {
            if (!double.TryParse(_value.ToString(), out double resultado))
            {
                throw ThrownException(resultado.GetType());
            }
            return resultado;
        }

        public double TryDouble(Func<Castable, double> onError)
        {
            if (_value == null) return onError(this);

            if (!double.TryParse(_value.ToString(), out double resultado))
            {
                resultado = onError(this);
            }
            return resultado;
        }

        public long ToInt64()
        {
            if (!TryIntegral(out long resultado))
            {
                throw ThrownException(resultado.GetType());
            }
            return resultado;
        }

        public long TryInt64(Func<Castable, long> onError)
        {
            if (_value == null) return onError(this);

            if (!TryIntegral(out long resultado))
            {
                resultado = onError(this);
            }
            return resultado;
        }

        public ulong ToUInt64()
        {
            if (!TryIntegral(out ulong resultado))
            {
                throw ThrownException(resultado.GetType());
            }
            return resultado;
        }

        public ulong TryUInt64(Func<Castable, ulong> onError)
        {
            if (_value == null) return onError(this);

            if (!TryIntegral(out ulong resultado))
            {
                resultado = onError(this);
            }
            return resultado;
        }

        public bool ToBoolean()
        {
            if (!TryBool(out bool resultado))
            {
                throw ThrownException(typeof(bool));
            }
            return resultado;
        }

        public bool TryBoolean(Func<Castable, bool> onError)
        {
            if (_value == null) return onError(this);

            if (!TryBool(out bool resultado))
            {
                resultado = onError(this);
            }

            return resultado;
        }

        public byte ToByte()
        {
            if (!TryIntegral(out byte resultado))
            {
                throw ThrownException(resultado.GetType());
            }
            return resultado;
        }

        public byte TryByte(Func<Castable, byte> onError)
        {
            if (_value == null) return onError(this);

            if (!TryIntegral(out byte resultado))
            {
                resultado = onError(this);
            }

            return resultado;
        }

        public byte[] ToBytes()
        {
            byte[] resultado = (byte[])_value;

            return resultado;
        }

        public byte[] TryBytes(Func<Castable, byte[]> onError)
        {
            if (_value == null) return onError(this);

            try
            {
                byte[] resultado = (byte[])_value;

                if (resultado == null)
                {
                    onError(this);
                }

                return resultado is null ? [] : resultado;
            }
            catch
            {
                return onError(this);
            }
        }

        public DateTime ToDateTime()
        {
            if (_value is DateTime fecha) return fecha;   // sin pasar por texto: conserva la fracción de segundo

            if (!DateTime.TryParse(_value.ToString(), out DateTime resultado))
            {
                throw ThrownException(resultado.GetType());
            }
            return resultado;
        }

        public DateTime TryDateTime(Func<Castable, DateTime> onError)
        {
            if (_value == null) return onError(this);
            if (_value is DateTime fecha) return fecha;

            if (!DateTime.TryParse(_value.ToString(), out DateTime resultado))
            {
                resultado = onError(this);
            }
            return resultado;
        }

        // Enteros: acepta "5" y también un decimal sin parte fraccionaria ("5.00", típico de columnas decimal).
        private bool TryIntegral<T>(out T result) where T : struct, INumber<T>, IMinMaxValue<T>
        {
            var s = _value?.ToString();

            if (T.TryParse(s, CultureInfo.CurrentCulture, out result)) return true;

            if (decimal.TryParse(s, NumberStyles.Number, CultureInfo.CurrentCulture, out var d)
                && d == decimal.Truncate(d)
                && d >= decimal.CreateSaturating(T.MinValue) && d <= decimal.CreateSaturating(T.MaxValue))
            {
                result = T.CreateChecked(d);
                return true;
            }

            result = default;
            return false;
        }

        private bool TryBool(out bool result)
        {
            if (_value is bool b) { result = b; return true; }

            var s = _value?.ToString()?.Trim();
            if (s == "1") { result = true; return true; }
            if (s == "0") { result = false; return true; }

            return bool.TryParse(s, out result);
        }

        public override string? ToString()
        {
            return _value != null ? _value.ToString() : "";
        }

        public string? TryString(Func<Castable, string> onError)
        {
            if (_value == null)
            {
                return onError(this);
            }

            return _value.ToString();
        }

        private Exception ThrownException(Type tipo)
        {
            return new Exception($"Unable to convert the value \"{_value}\" to the type \"{tipo.Name}\"");
        }
    }
}
