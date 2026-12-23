using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace ModpacksMod
{
    /// <summary>A failed request. The message can be shown to the player.</summary>
    public class WebException : Exception
    {
        public WebException(string message, Exception inner = null) : base(message, inner)
        {
        }
    }

    public static class Web
    {
        const float StallTimeout = 30;

        /// <summary>Returns null if the page doesn't exist.</summary>
        public static async Task<string> GetText(string url)
        {
            using (var request = UnityWebRequest.Get(url))
            {
                if (!await Send(request, null, CancellationToken.None))
                    return null;
                return request.downloadHandler.text;
            }
        }

        /// <param name="progress">Gets a value from 0 to 1.</param>
        public static async Task<byte[]> Download(string url, Action<float> progress, CancellationToken cancel)
        {
            using (var request = UnityWebRequest.Get(url))
            {
                if (!await Send(request, progress, cancel))
                    throw new WebException("The file doesn't exist anymore.");
                return request.downloadHandler.data;
            }
        }

        static async Task<bool> Send(UnityWebRequest request, Action<float> progress, CancellationToken cancel)
        {
            var operation = request.SendWebRequest();
            var received = 0ul;
            var lastChange = Time.realtimeSinceStartup;
            while (!operation.isDone)
            {
                if (cancel.IsCancellationRequested)
                {
                    request.Abort();
                    cancel.ThrowIfCancellationRequested();
                }

                if (request.downloadedBytes != received)
                {
                    received = request.downloadedBytes;
                    lastChange = Time.realtimeSinceStartup;
                }
                else if (Time.realtimeSinceStartup - lastChange > StallTimeout)
                {
                    request.Abort();
                    throw new WebException("The server stopped answering.");
                }

                progress?.Invoke(Mathf.Clamp01(request.downloadProgress));
                await Task.Yield();
            }

            if (request.responseCode == 404)
                return false;
            if (request.result == UnityWebRequest.Result.ConnectionError)
                throw new WebException("No connection to " + request.uri.Host + ".");
            if (request.result != UnityWebRequest.Result.Success || request.responseCode != 200)
                throw new WebException(request.uri.Host + " answered with error " + request.responseCode + ".");
            return true;
        }
    }
}
