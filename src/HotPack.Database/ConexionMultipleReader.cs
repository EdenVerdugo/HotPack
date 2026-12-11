using System;
using System.Collections.Generic;
using Microsoft.Data.SqlClient;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace HotPack.Database
{
    public class ConexionMultipleReader
    {
        public readonly SqlDataReader reader;
        private readonly CancellationToken cancellationToken;
        private bool next = true;

        public ConexionMultipleReader(SqlDataReader reader, CancellationToken cancellationToken = default)
        {
            this.reader = reader;
            this.cancellationToken = cancellationToken;
        }

        //public T? ReadSingleOrDefault<T>()
        //{
        //    return reader.ReadSingleOrDefault<T>();
        //}

        public async Task<T?> ResultsToObjectAsync<T>()
        {
            return (await ReadAsync<T>(firstOnly: true)).FirstOrDefault();
        }

        public Task<List<T>> ResultsAsync<T>() => ReadAsync<T>(firstOnly: false);

        private async Task<List<T>> ReadAsync<T>(bool firstOnly)
        {
            if (!next)
            {
                throw new Exception("No hay mas recordsets que leer");
            }

            cancellationToken.ThrowIfCancellationRequested();
            var list = ConexionMapper.Map<T>(reader, firstOnly);

            next = await reader.NextResultAsync(cancellationToken);

            return list;
        }
    }
}
