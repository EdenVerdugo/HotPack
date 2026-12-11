using HotPack.App;
using HotPack.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace HotPack.Utilities
{
    public class Log
    {
        //public static readonly string LogPath = @"C:\Logs\" + Globals.ApplicationName + ".log";
        private static readonly object _lock = new();
        private string _Path = "";

        private static string GetLogName(string directory = "")
        {
            if (string.IsNullOrEmpty(directory))
            {
                directory = $@"C:\Logs\{Globals.Instance.ApplicationName}\{DateTime.Now.ToString("yyyy")}\{DateTime.Now.ToString("MM")}";
            }

            DirectoryHelper.CreateDirectories(directory);

            var fileName = $@"[{DateTime.Now.ToString("yyyy-MM-dd")}] {Globals.Instance.ApplicationName}.log";

            return Path.Combine(directory, fileName);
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

            if (string.IsNullOrEmpty(path))
            {
                path = GetLogName();
            }

            var dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            // Append (las entradas nuevas van al final); lock entre hilos, FileShare entre procesos.
            lock (_lock)
            {
                using var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                using var escritor = new StreamWriter(fs);
                escritor.WriteLine(string.Format("[ {0} ] {1}", DateTime.Now.ToString("yyyy-MM-dd hh:mm:ss tt"), message));
            }

        }
    }
}
