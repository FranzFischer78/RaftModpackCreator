using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ModpacksMod
{
    public enum Sharing
    {
        /// <summary>The file only lists the mods. They are downloaded from RaftModding.</summary>
        Download,

        /// <summary>The mods are inside the file.</summary>
        Included
    }

    public class ModEntry
    {
        [JsonProperty("slug")] public string Slug;
        [JsonProperty("name")] public string Name;

        /// <summary>The oldest version that is good enough. Empty means "the newest one".</summary>
        [JsonProperty("version")] public string Version = "";

        [JsonProperty("permanent")] public bool Permanent;

        /// <summary>Where the mod is inside the modpack file, or null if it isn't included.</summary>
        [JsonProperty("file", NullValueHandling = NullValueHandling.Ignore)] public string File;

        [JsonProperty("sha256", NullValueHandling = NullValueHandling.Ignore)] public string Sha256;

        /// <summary>Values for the settings the mod has through Extra Settings API, by setting name. Null if none are shared.</summary>
        [JsonProperty("settings", NullValueHandling = NullValueHandling.Ignore)] public JObject Settings;

        [JsonIgnore] public string DisplayName => string.IsNullOrEmpty(Name) ? Slug : Name;

        public ModEntry Clone()
        {
            return (ModEntry)MemberwiseClone();
        }
    }

    public class Modpack
    {
        public string Slug;
        public string Name = "";
        public string Author = "";
        public string Description = "";
        public string Version = "1.0";
        public Sharing Sharing = Sharing.Download;
        public List<ModEntry> Mods = new List<ModEntry>();

        /// <summary>The settings of the mods are in the modpack too.</summary>
        public bool SharesSettings;

        /// <summary>The .rmod file this modpack was read from, or null if it was never saved.</summary>
        public string FilePath;

        /// <summary>Made with version 1.3 of this mod.</summary>
        public bool IsLegacy;

        /// <summary>The file is cut off or broken, so mods inside it can't be used.</summary>
        public bool IsDamaged;

        public bool Contains(string slug)
        {
            return Mods.Any(m => Slugs.Same(m.Slug, slug));
        }
    }

    public static class Slugs
    {
        public const string ThisMod = "modpacks";

        public static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The same rule the loader uses. Also keeps slugs safe to use in file names and addresses.</summary>
        public static bool IsValid(string slug)
        {
            return !string.IsNullOrEmpty(slug)
                && slug.Length <= 64
                && slug.All(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '.' || c == '_')
                && !slug.All(char.IsDigit)
                && slug.Trim('.').Length > 0;
        }

        /// <summary>Turns a name into a slug, for example "My Pack!" into "my-pack".</summary>
        public static string FromName(string name)
        {
            var text = new string((name ?? "").ToLowerInvariant()
                .Select(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9' ? c : '-').ToArray());
            while (text.Contains("--"))
                text = text.Replace("--", "-");
            text = text.Trim('-');
            return text.Length > 40 ? text.Substring(0, 40).Trim('-') : text;
        }

        /// <summary>Reads the slug from an address like https://www.raftmodding.com/api/v1/mods/my-mod/version.txt.</summary>
        public static string FromUpdateUrl(string url)
        {
            const string marker = "/api/v1/mods/";
            url = (url ?? "").ToLowerInvariant();
            var start = url.IndexOf(marker, StringComparison.Ordinal);
            if (start < 0 || !url.Contains("raftmodding.com"))
                return null;
            var slug = url.Substring(start + marker.Length).Split('/')[0];
            return IsValid(slug) && slug != "your-mod-slug-here" ? slug : null;
        }
    }

    public static class Versions
    {
        public static bool IsOlder(string installed, string wanted)
        {
            return Compare(installed, wanted) < 0;
        }

        public static bool Same(string a, string b)
        {
            return Compare(a, b) == 0;
        }

        /// <summary>Compares number by number, so 1.10 is newer than 1.9 and 1.0 equals 1.0.0.</summary>
        public static int Compare(string a, string b)
        {
            var left = Parse(a, out var leftSuffix);
            var right = Parse(b, out var rightSuffix);
            for (var i = 0; i < Math.Max(left.Count, right.Count); i++)
            {
                var result = (i < left.Count ? left[i] : 0).CompareTo(i < right.Count ? right[i] : 0);
                if (result != 0)
                    return result;
            }

            // A suffix marks a version before the final one: 1.0-beta is older than 1.0.
            if (leftSuffix.Length == 0 || rightSuffix.Length == 0)
                return rightSuffix.Length.CompareTo(leftSuffix.Length);
            return string.Compare(leftSuffix, rightSuffix, StringComparison.OrdinalIgnoreCase);
        }

        static List<long> Parse(string version, out string suffix)
        {
            version = (version ?? "").Trim().TrimStart('v', 'V');
            var end = 0;
            while (end < version.Length && (char.IsDigit(version[end]) || version[end] == '.'))
                end++;
            suffix = version.Substring(end).Trim('-', ' ');
            return version.Substring(0, end).Split('.')
                .Select(part => long.TryParse(part, out var number) ? number : 0).ToList();
        }
    }
}
