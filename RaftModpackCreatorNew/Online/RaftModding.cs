using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ModpacksMod
{
    /// <summary>A version of a mod on raftmodding.com.</summary>
    public class OnlineVersion
    {
        public string Version;
        public string Url;

        /// <summary>Null for a few old uploads.</summary>
        public string Sha256;
    }

    public class OnlineMod
    {
        public string Slug;
        public string Name;

        /// <summary>Newest first.</summary>
        public List<OnlineVersion> Versions = new List<OnlineVersion>();

        /// <summary>The exact version if it is there, otherwise the newest one.</summary>
        public OnlineVersion Pick(string version, bool exactOnly)
        {
            var exact = string.IsNullOrEmpty(version) ? null : Versions.Find(v => v.Version == version)
                ?? Versions.Find(v => ModpacksMod.Versions.Same(v.Version, version));
            return exact ?? (exactOnly ? null : Versions.FirstOrDefault());
        }
    }

    public static class RaftModding
    {
        public const string Website = "https://www.raftmodding.com";

        /// <summary>Returns null if the mod isn't on RaftModding.</summary>
        /// <exception cref="WebException">RaftModding can't be reached.</exception>
        public static async Task<OnlineMod> Find(string slug)
        {
            if (!Slugs.IsValid(slug))
                return null;
            var json = await Web.GetText(Website + "/api/v1/mods/" + Uri.EscapeDataString(slug));
            return json == null ? null : Parse(json);
        }

        public static OnlineMod Parse(string json)
        {
            try
            {
                var data = JObject.Parse(json);
                return new OnlineMod
                {
                    Slug = (string)data["id"],
                    Name = (string)data["title"],
                    Versions = (data["mod-versions"] as JArray ?? new JArray())
                        .Where(v => !string.IsNullOrEmpty((string)v["downloadUrl"]))
                        .Select(v => new OnlineVersion
                        {
                            Version = (string)v["version"],
                            Url = ToDownloadUrl((string)v["downloadUrl"]),
                            Sha256 = (string)v["fileHashSha256"]
                        })
                        .Where(v => v.Url != null)
                        .OrderByDescending(v => v.Version, Comparer<string>.Create(ModpacksMod.Versions.Compare))
                        .ToList()
                };
            }
            catch (Exception e) when (e is JsonException || e is FormatException || e is InvalidCastException)
            {
                throw new WebException("RaftModding sent an answer that can't be read.", e);
            }
        }

        // Without the flag, the website answers with a page about its virus scan instead of the file.
        static string ToDownloadUrl(string url)
        {
            if (!Uri.TryCreate(new Uri(Website), url, out var full) || full.Scheme != "https")
                return null;
            return full.AbsoluteUri + (full.Query.Length > 0 ? "&" : "?") + "ignoreVirusScan=true";
        }
    }
}
