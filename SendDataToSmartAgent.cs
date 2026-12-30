using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;

namespace InterfaceRecordImporter
{
    public class SendDataToSmartAgent
    {
        // one client per instance (2026-12-30): it was static, so StoreError's own instance
        // replaced and then disposed the client a pass was sending with
        private HttpClient SmartAgentClient;
        private static string APIKey = "a6bae5be-6610-47ad-84bd-d598defea3db";

        public SendDataToSmartAgent()
        {
            SmartAgentClient = new HttpClient();
            SmartAgentClient.BaseAddress = new Uri(GlobalSettings.MyAppSettings.ServerIP);
            SmartAgentClient.Timeout = TimeSpan.FromSeconds(60);
            SmartAgentClient.DefaultRequestHeaders.Accept.Clear();
            SmartAgentClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
           // SmartAgentClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
            
            SmartAgentClient.DefaultRequestHeaders.Add("APIKey", APIKey);
            
        }

        public void Dispose()
        {
            SmartAgentClient.Dispose();
        }

        public  async Task<String> SendFileToSmartAgent(string Data, string FileName)
        {
            // String Query = "api/Interface/PostStoreInterfaceRecord?InterfaceRecord=" + System.Web.HttpUtility.UrlEncode(StringCipher.Encrypt(Data, new NetworkCredential("", GlobalSettings.PassPhrase).Password))  + "&FileName=" + FileName;
            String Query = "api/Interface/PostStoreInterfaceRecord?FileName=" + FileName;
            String MyResponse = null;
            //SmartAgentClient;
            InterfaceRecord MyInterfaceRecord = new InterfaceRecord();
            MyInterfaceRecord.FileName = FileName;
            //MyInterfaceRecord.Record = StringCipher.Encrypt(Data, new NetworkCredential("", GlobalSettings.PassPhrase).Password);
            MyInterfaceRecord.Record = Data;
            string json =  JsonConvert.SerializeObject(MyInterfaceRecord);
            HttpContent httpcontent = new StringContent(json, Encoding.UTF8, "application/json");
            
            //SmartAgentClient.
            HttpResponseMessage response = await SmartAgentClient.PostAsync(Query, httpcontent).ConfigureAwait(false); 
            if (response.IsSuccessStatusCode)
            {
                MyResponse = "OK";
            }
            else
            {  MyResponse = "ERROR"; }
            httpcontent.Dispose();
            return MyResponse;
         
        }
        /// <summary>What the server did with one record.</summary>
        public class SendResult
        {
            public bool Ok { get; set; }
            /// <summary>the HTTP status; 0 = the server did not answer</summary>
            public int StatusCode { get; set; }
            /// <summary>why it was not sent, in words; "" when it was</summary>
            public string Error { get; set; } = "";
            /// <summary>
            /// The server answered and refused this record: it could not read or store it (500), or
            /// would not take it (400, 413, 415, 422). Anything else (no answer, 401 wrong key,
            /// 404 wrong address, 502 / 503 server down) says nothing about the record.
            /// </summary>
            public bool Refused
            {
                get { return StatusCode == 500 || StatusCode == 400 || StatusCode == 413 || StatusCode == 415 || StatusCode == 422; }
            }
        }

        /// <summary>
        /// Sends one record and says what happened (2026-12-30). It does not throw: no answer,
        /// a refused connection or a time-out comes back as StatusCode 0 with the reason in Error.
        /// </summary>
        public async Task<SendResult> SendFile(string Data, string FileName)
        {
            SendResult result = new SendResult();
            try
            {
                InterfaceRecord MyInterfaceRecord = new InterfaceRecord();
                MyInterfaceRecord.FileName = FileName;
                MyInterfaceRecord.Record = Data;
                using (HttpContent httpcontent = new StringContent(JsonConvert.SerializeObject(MyInterfaceRecord), Encoding.UTF8, "application/json"))
                using (HttpResponseMessage response = await SmartAgentClient.PostAsync("api/Interface/PostStoreInterfaceRecord?FileName=" + FileName, httpcontent).ConfigureAwait(false))
                {
                    result.StatusCode = (int)response.StatusCode;
                    result.Ok = response.IsSuccessStatusCode;
                    if (!result.Ok)
                    {
                        if (result.StatusCode == 401)
                        { result.Error = "the server does not accept this program (401, API key)"; }
                        else
                        { result.Error = "the server answered " + result.StatusCode + " " + response.ReasonPhrase; }
                    }
                }
            }
            catch (TaskCanceledException)
            {
                result.Error = "no answer from the server (timed out)";
            }
            catch (Exception ex)
            {
                Exception inner = ex;
                while (inner.InnerException != null)
                { inner = inner.InnerException; }
                result.Error = "the server cannot be reached: " + inner.Message;
            }
            return result;
        }

        //ByVal ErrorNumber As Integer,
        //ByVal ErrorDescription As String,
        //ByVal ErrorSource As String,
        //                  ByVal ProgramCode As String,
        //                  ByVal ProgramMode As String,
        //                  ByVal FunctionName As String)
        // Program Code 2 characters, Program Mode 2 characters
        public async Task<String> SendErrorToSmartAgent(int ErrorNumber, 
                                                        string ErrorDescription, 
                                                        string ErrorSource,
                                                        string ProgramCode,
                                                        string ProgramMode,
                                                        string FunctionName)
        {
            String Query = "api/Interface/GetStoreError?ErrorNumber=" + ErrorNumber +"&ErrorDescription="+ErrorDescription+"&ErrorSource="+ErrorSource+"&ProgramCode="+ProgramCode+"&ProgramMode="+ProgramMode+"&FunctionName="+FunctionName;
            String MyResponse = null;
            HttpResponseMessage response = await SmartAgentClient.GetAsync(Query).ConfigureAwait(continueOnCapturedContext: false);
            if (response.IsSuccessStatusCode)
            {   //MyResponse = await response.Content.ReadAsAsync<string>();
                MyResponse = "OK";
            }
            else
            { MyResponse = "ERROR"; }
            return MyResponse;
        }


        static async Task<String> GetStoreInterfaceRecordAsync(string path)
        {
            String MyResponse = null;
            //HttpResponseMessage response = await SmartAgentClient.GetAsync(path);
            //if (response.IsSuccessStatusCode)
           // {
                //MyResponse = await response.Content.ReadAsAsync<string>();
               // MyResponse = "OK";
            //}
            return MyResponse;
        }

        public class InterfaceRecord
        {
            public string FileName { get; set; }

            public string Record { get; set; }

        }

    }
}
