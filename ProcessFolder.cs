using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.IO;
using System.Windows.Threading;

namespace InterfaceRecordImporter
{
    public class ProcessFolder
    {

        public void StartProcess(string [] FileList, string GDS, string FolderPath)
        {
            _ProcessFolder(FileList, GDS, FolderPath);
        }

        /* ---------------------------------------------------------------------------------
           Records that could not be sent (2026-12-30). Kept in memory between two passes.
           - The server did not answer, or does not accept this program (wrong key, wrong
             address): nothing is wrong with the record. The pass stops there and the next
             pass tries again; the files stay in \SmartAgent.
           - The server answered and refused the record (it could not read or store it):
             the same record is tried again later and later (30 seconds, 1 minute, 2... up
             to 15 minutes), not at every pass. Once it has been refused ErrorAfterRefusals
             times AND is older than ErrorAfterDays days, it goes to \SmartAgent\Error.
           --------------------------------------------------------------------------------- */
        public const int ErrorAfterRefusals = 5;
        public const int ErrorAfterDays = 3;

        private class Refusal
        {
            public int Count;
            public DateTime NextTry;
        }

        private static readonly Dictionary<string, Refusal> Refusals = new Dictionary<string, Refusal>(StringComparer.OrdinalIgnoreCase);
        private static readonly object Gate = new object();

        /// <summary>What one pass over a folder did.</summary>
        public class Result
        {
            public int Sent;
            /// <summary>records still in \SmartAgent after the pass</summary>
            public int Waiting;
            public int MovedToError;
            /// <summary>why the last record that failed was not sent; "" when none failed</summary>
            public string Error = "";
        }

        /// <summary>False while a refused record is waiting for its next try.</summary>
        public static bool IsDue(string FileName)
        {
            lock (Gate)
            {
                Refusal refusal;
                return !Refusals.TryGetValue(FileName, out refusal) || refusal.NextTry <= DateTime.Now;
            }
        }

        private static int Refused(string FileName)
        {
            lock (Gate)
            {
                Refusal refusal;
                if (!Refusals.TryGetValue(FileName, out refusal))
                {
                    refusal = new Refusal();
                    Refusals[FileName] = refusal;
                }
                refusal.Count++;
                double Seconds = Math.Min(15 * 60, 30 * Math.Pow(2, Math.Min(refusal.Count - 1, 10)));
                refusal.NextTry = DateTime.Now.AddSeconds(Seconds);
                return refusal.Count;
            }
        }

        private static void Forget(string FileName)
        {
            lock (Gate)
            {
                Refusals.Remove(FileName);
            }
        }

        public Result _ProcessFolder(string[] FileList, string GDS, string FolderPath)
        {
            Result result = new Result();
            SendDataToSmartAgent MyClass = null;
            string FileContent = "";
            FileInfo fileinfo;
            string ProcessedFolderPath = FolderPath + "\\SmartAgent\\Processed\\";
            string ErrorFolderPath = FolderPath + "\\SmartAgent\\Error\\";

            try
            {
                MyClass = new SendDataToSmartAgent();

                foreach (string FileName in FileList)
                {
                    if (!File.Exists(FileName))
                    {
                        Forget(FileName);
                        continue;
                    }
                    if (!IsDue(FileName))
                    { continue; }

                    fileinfo = new FileInfo(FileName);

                    try
                    {
                        using (FileStream fs = new FileStream(FileName, FileMode.Open, FileAccess.Read, FileShare.None))
                        using (StreamReader reader = new StreamReader(fs))
                        {
                            FileContent = reader.ReadToEnd();
                        }
                    }
                    catch (IOException)
                    {
                        // still being written or held by another program: the next pass takes it
                        continue;
                    }

                    SendDataToSmartAgent.SendResult sent = MyClass.SendFile(FileContent, fileinfo.Name).Result;

                    if (sent.Ok)
                    {
                        try
                        {
                            if (File.Exists(ProcessedFolderPath + fileinfo.Name))
                            { File.Delete(ProcessedFolderPath + fileinfo.Name); }
                            File.Move(FileName, ProcessedFolderPath + fileinfo.Name);
                            Forget(FileName);
                            result.Sent++;
                        }
                        catch (Exception ex)
                        {
                            // sent, but the file could not be moved: it is sent again at the next pass,
                            // and the server skips a record it already has
                            result.Error = "sent, but the file could not be moved to Processed: " + ex.Message;
                            Log.WriteOnceEvery("move|" + FileName, 10, GDS + " " + fileinfo.Name + ": " + result.Error);
                        }
                        continue;
                    }

                    result.Error = sent.Error;

                    if (!sent.Refused)
                    {
                        // nothing wrong with the record: the other files would fail the same way
                        Log.WriteOnceEvery("send|" + FolderPath, 10,
                                           GDS + ": the records are not being sent to " + GlobalSettings.MyAppSettings.ServerIP + ": " + sent.Error);
                        break;
                    }

                    int Count = Refused(FileName);
                    if (Count >= ErrorAfterRefusals && fileinfo.CreationTime < DateTime.Now.AddDays(-ErrorAfterDays))
                    {
                        try
                        {
                            Directory.CreateDirectory(ErrorFolderPath);
                            if (File.Exists(ErrorFolderPath + fileinfo.Name))
                            { File.Delete(ErrorFolderPath + fileinfo.Name); }
                            File.Move(FileName, ErrorFolderPath + fileinfo.Name);
                            Forget(FileName);
                            result.MovedToError++;
                            Log.Write(GDS + " " + fileinfo.Name + ": refused " + Count + " times (" + sent.Error + "), moved to " + ErrorFolderPath);
                        }
                        catch (Exception ex)
                        {
                            Log.WriteOnceEvery("error|" + FileName, 60, GDS + " " + fileinfo.Name + ": could not be moved to the Error folder: " + ex.Message);
                        }
                    }
                    else
                    {
                        Log.Write(GDS + " " + fileinfo.Name + ": refused by the server, try " + Count + " (" + sent.Error + ")");
                    }
                }
            }
            catch (Exception ex)
            {
                Exception inner = ex;
                while (inner.InnerException != null)
                { inner = inner.InnerException; }
                result.Error = inner.Message;
                Log.WriteOnceEvery("pass|" + FolderPath, 10, GDS + ": sending the records failed: " + inner.Message);
            }
            finally
            {
                if (MyClass != null)
                { MyClass.Dispose(); }
            }

            foreach (string FileName in FileList)
            {
                if (File.Exists(FileName))
                { result.Waiting++; }
            }

            return result;

        }
            /*
            public void MyProcessFolder(string FolderPath, string Interface)
            {
                string[] FileList;
                int Counter = 0;
                string MyFileName = "";
                string TFileName = "";
                string TStatus = "";

                int StartOverCount = 0;
                string Response = "";
                bool EmptyFolder = true;
                int FileSuccessFullySent = 0;
                bool NewRecord = false;
                Task<String> task;
                string CopyPath = GlobalSettings.MyAppSettings.DuplicateFilesFolderLocation;
                SendDataToSmartAgent MyClass = null;

                try
                {
                    if (Interface == "A")
                    {
                        //AmadeusFileWatcher.EnableRaisingEvents = false;
                        if (CopyPath != "")
                        { CopyPath += "/Amadeus"; }
                       // UpdateStatus("New Amadeus Records...");
                    }
                    else if (Interface == "S")
                    {
                       // SabreFileWatcher.EnableRaisingEvents = false;
                        if (CopyPath != "")
                        { CopyPath += "/Sabre"; }
                       // UpdateStatus("New Sabre Records...");
                    }
                    else if (Interface == "P")
                    {
                        //ApolloFileWatcher.EnableRaisingEvents = false;
                        if (CopyPath != "")
                        { CopyPath += "/Apollo"; }
                       // UpdateStatus("New Apollo Records...");
                    }
                    else if (Interface == "W")
                    {
                        //WorldspanFileWatcher.EnableRaisingEvents = false;
                        if (CopyPath != "")
                        { CopyPath += "/Worldspan"; }
                       // UpdateStatus("New Worldspan Records...");
                    }

                    //SetupFolders();

                StartOver:
                    FileList = Directory.GetFiles(FolderPath);
                    if (FileList.Length > 0)
                    {
                        EmptyFolder = false;
                        MyClass = new SendDataToSmartAgent();
                        foreach (string FileName in FileList)
                        {
                            if (File.Exists(FileName))
                            {
                                MyFileName = new FileInfo(FileName).Name;

                                if (!File.Exists(FolderPath + "/SmartAgent/Processed/" + MyFileName))
                                {
                                    if (!File.Exists(FolderPath + "/SmartAgent/" + MyFileName))
                                    { File.Copy(FileName, FolderPath + "/SmartAgent/" + MyFileName); }
                                    // Copies to selected folder
                                    if (GlobalSettings.MyAppSettings.DuplicateFilesFolderLocation != "")
                                    {
                                        try
                                        {
                                            File.Copy(FileName, CopyPath + '/' + MyFileName);
                                        }
                                        catch (Exception ex)
                                        {
                                            UpdateStatus("Error Copying Files: " + ex.Message);
                                            if (ex.InnerException != null)
                                            {
                                                StoreError(ex.HResult, ex.Message + ex.StackTrace + "/n" + ex.InnerException.Message + ex.InnerException.StackTrace, "Copy File " + ex.Source, "UR", "PF", "Process Folder");
                                            }
                                            else
                                            {
                                                StoreError(ex.HResult, ex.Message + ex.StackTrace, "Process Folder " + ex.Source, "UR", "PF", "Process Folder");
                                            }
                                        }

                                    }
                                    NewRecord = true;
                                }
                            }
                        }
                        FileList = Directory.GetFiles(FolderPath + "/SmartAgent");

                    }
                    if (NewRecord)
                    {
                        foreach (string FileName in FileList)
                        {
                        TryAgain:
                            try
                            {   //Console.WriteLine(name);
                                if (File.Exists(FileName))
                                {

                                   // FileStream fs = new FileStream(@”c:\test.txt”, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                                   // StreamReader sr = new StreamReader(fs);
                                   // txtContents.Text = sr.ReadToEnd();
                                   // sr.Close();


                                    // Create a file to write to.
                                    string FileContent = File.ReadAllText(FileName);
                                    // if (FileContent.Substring(0, 2) == "AA" || FileContent.Substring(0, 3) == "AIR")
                                    // {
                                    if (FileContent.Substring(0, 2) == "AA")
                                    { Interface = "S"; }
                                    else if (FileContent.Substring(0, 3) == "AIR")
                                    { Interface = "A"; }

                                    Dispatcher.Invoke(() =>
                                    {
                                        this.ShowRecord(FileContent);
                                        ChangeTaskBarIcon("B");
                                    });
                                    // MyClass = new SendDataToSmartAgent();
                                    MyFileName = new FileInfo(FileName).Name;

                                    if (Interface == "A")
                                    {
                                        TFileName = "Amadeus";
                                        TStatus = "Sending Amadeus File: " + MyFileName;
                                    }
                                    else if (Interface == "S")
                                    {
                                        TFileName = MyFileName;
                                        TStatus = "Sending Sabre File: " + MyFileName;
                                    }
                                    else if (Interface == "P")
                                    {
                                        TFileName = MyFileName;
                                        TStatus = "Sending Apollo File: " + MyFileName;
                                    }
                                    else if (Interface == "W")
                                    {
                                        TFileName = MyFileName;
                                        TStatus = "Sending Worldspan File: " + MyFileName;
                                    }

                                    UpdateStatus(TStatus);
                                    task = MyClass.SendFileToSmartAgent(FileContent, FileName, FolderPath, TFileName);
                                    task.Wait();
                                    Response = task.Result;


                                    if (Response == "OK")
                                    {
                                        FileSuccessFullySent++;
                                        if (File.Exists(FolderPath + "/SmartAgent/Processed/" + MyFileName))
                                        { File.Delete(FolderPath + "/SmartAgent/Processed/" + MyFileName); }
                                        File.Move(FileName, FolderPath + "/SmartAgent/Processed/" + MyFileName);
                                    }

                                    task.Dispose();
                                    //}
                                    //else
                                    // {
                                    //     File.Move(FileName, FolderPath + "/SmartAgent/Processed/" + new FileInfo(FileName).Name);
                                    // }
                                }
                            }
                            catch (Exception ex)
                            {
                                UpdateStatus("Error Processing Files: " + ex.Message);
                                if (ex.InnerException != null)
                                { StoreError(ex.HResult, ex.Message + ex.StackTrace + "/n" + ex.InnerException.Message + ex.InnerException.StackTrace, "Process Folder " + ex.Source, "UR", "PF", "Process Folder"); }
                                else
                                { StoreError(ex.HResult, ex.Message + ex.StackTrace, "Process Folder " + ex.Source, "UR", "PF", "Process Folder"); }

                                Counter++;
                                if (Counter < 5)
                                {
                                    System.Threading.Thread.Sleep(2000);
                                    goto TryAgain;
                                }
                            }

                        }
                    }
                    FileList = Directory.GetFiles(FolderPath);
                    if (FileList.Length > 0 && StartOverCount <= 10)
                    {
                        StartOverCount++;
                        goto StartOver;
                    }
                    if (MyClass != null)
                    { MyClass.Dispose(); }
                    if (Interface == "A")
                    { AmadeusFileWatcher.EnableRaisingEvents = true; }
                    else if (Interface == "S")
                    { SabreFileWatcher.EnableRaisingEvents = true; }
                    else if (Interface == "P")
                    { ApolloFileWatcher.EnableRaisingEvents = true; }
                    else if (Interface == "W")
                    { WorldspanFileWatcher.EnableRaisingEvents = true; }
                    ChangeTaskBarIcon("G");
                    MyClass = null;
                    if (EmptyFolder)
                    { UpdateStatus("Done Checking Folder, No New Records Found... "); }
                    else
                    { UpdateStatus("Done Sending Records, " + FileSuccessFullySent.ToString() + " Records Were Transmitted... "); }
                }
                catch (Exception ex)
                {
                    UpdateStatus("Error: " + ex.Message);
                    if (ex.InnerException != null)
                    { StoreError(ex.HResult, ex.Message + ex.StackTrace + "/n" + ex.InnerException.Message + ex.InnerException.StackTrace, "Process Folder (Outer try) " + ex.Source, "UR", "PF", "Process Folder"); }
                    else
                    { StoreError(ex.HResult, ex.Message + ex.StackTrace, "Process Folder (Outer Try) " + ex.Source, "UR", "PF", "Process Folder"); }

                }
            }*/

        }
}
