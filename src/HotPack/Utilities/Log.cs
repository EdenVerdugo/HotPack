using HotPack.App;
using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace HotPack.Utilities
{
    public class Log
    {
        private static readonly object _lock = new();
        private string _Path = "";

        private static string GetLogName(string directory = "")
        {
            var now = DateTime.Now;
            var app = Globals.Instance.ApplicationName;

            if (string.IsNullOrEmpty(directory))
            {
                directory = Path.Combine(@"C:\Logs", app ?? "", now.ToString("yyyy"), now.ToString("MM"));
            }

            return Path.Combine(directory, $"[{now:yyyy-MM-dd}] {app}.log");
        }

        public Log()
        {

        }

        public Log(string path)
        {
            _Path = path;
        }

        public void WriteLog(string message)
        {
            _Write(message, _Path);
        }

        public static void Write(string message)
        {
            _Write(message, GetLogName());
        }

        public static void Write(string message, string saveDirectory)
        {
            _Write(message, GetLogName(saveDirectory));
        }

        private static void _Write(string message, string path)
        {
            try
            {
                // Si se dio un directorio, se genera el nombre de archivo dentro de él.
                if (string.IsNullOrEmpty(path)) path = GetLogName();
                else if (Directory.Exists(path)) path = GetLogName(path);

                var dir = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                var line = $"[ {DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} ] {message}";

                // Append; lock entre hilos, Mutex con nombre entre procesos (uno por archivo).
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToLowerInvariant())));
                lock (_lock)
                {
                    using var mutex = new Mutex(false, @"Global\HotPackLog_" + hash);
                    try { mutex.WaitOne(); }
                    catch (AbandonedMutexException) { } // otro proceso murió con el mutex; lo tenemos igual

                    try
                    {
                        using var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                        using var escritor = new StreamWriter(fs);
                        escritor.WriteLine(line);
                    }
                    finally
                    {
                        mutex.ReleaseMutex();
                    }
                }
            }
            catch
            {
                // El log nunca debe lanzar: se usa dentro de catch y enmascararía la excepción original.
            }
        }
    }
}
