// IHttpPost over UnityWebRequest (works on every platform, WebGL included).
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine.Networking;

namespace CrookedCop.Net
{
    public class UnityHttp : IHttpPost
    {
        public async Task<HttpReply> Post(string url, string json, IDictionary<string, string> headers)
        {
            using var req = new UnityWebRequest(url, "POST");
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            foreach (var h in headers) req.SetRequestHeader(h.Key, h.Value);

            var op = req.SendWebRequest();
            while (!op.isDone) await Task.Yield();

            return new HttpReply { Ok = req.result == UnityWebRequest.Result.Success, Text = req.downloadHandler.text };
        }
    }
}
