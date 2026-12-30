using System;
using System.Collections.Generic;
using System.IO;

namespace InterfaceRecordImporter
{
    /// <summary>
    /// A plain text log, one file per day, kept 30 days:
    /// %LOCALAPPDATA%\InterfaceRecordImporter\Logs\yyyy-MM-dd.log
    /// Written when a record could not be sent, a folder could not be reached or a pass failed,
    /// so there is a trace on the PC even when the server cannot be reached.
    /// It never throws: a log that cannot be written must not stop the records.
    /// </summary>
    static class Log
    {
        private const int DaysKept = 30;
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, DateTime> LastWritten = new Dictionary<string, DateTime>();
        private static string LastCleanupDay = "";

        public static string Folder
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                    "InterfaceRecordImporter", "Logs");
            }
        }

        public static void Write(string Message)
        {
            try
            {
                lock (Gate)
                {
                    string Day = DateTime.Now.ToString("yyyy-MM-dd");
                    Directory.CreateDirectory(Folder);
                    File.AppendAllText(Path.Combine(Folder, Day + ".log"),
                                       DateTime.Now.ToString("HH:mm:ss") + "  " + Message + Environment.NewLine);
                    if (LastCleanupDay != Day)
                    {
                        LastCleanupDay = Day;
                        RemoveOldFiles();
                    }
                }
            }
            catch (Exception)
            {
            }
        }

        /// <summary>
        /// The same line at most once every so many minutes (per key), for a problem that
        /// comes back at every pass: the server is down, a folder is not reachable.
        /// </summary>
        public static void WriteOnceEvery(string Key, int Minutes, string Message)
        {
            try
            {
                lock (Gate)
                {
                    DateTime Last;
                    if (LastWritten.TryGetValue(Key, out Last) && Last > DateTime.Now.AddMinutes(-Minutes))
                    { return; }
                    LastWritten[Key] = DateTime.Now;
                }
                Write(Message);
            }
            catch (Exception)
            {
            }
        }

        private static void RemoveOldFiles()
        {
            try
            {
                foreach (string FileName in Directory.GetFiles(Folder, "*.log"))
                {
                    if (File.GetLastWriteTime(FileName) < DateTime.Now.AddDays(-DaysKept))
                    { File.Delete(FileName); }
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
