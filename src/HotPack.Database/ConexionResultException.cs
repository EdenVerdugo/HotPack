namespace HotPack.Database
{
    /// <summary>
    /// El stored procedure reportó fallo (parámetro de resultado en false).
    /// <see cref="Exception.Message"/> es el mensaje del SP; <see cref="Code"/> y <see cref="Bag"/> vienen de sus OUTPUT.
    /// </summary>
    public class ConexionResultException : Exception
    {
        public int Code { get; }
        public IReadOnlyDictionary<string, object> Bag { get; }

        public ConexionResultException(string message, int code, IReadOnlyDictionary<string, object> bag) : base(message)
        {
            Code = code;
            Bag = bag;
        }
    }
}
