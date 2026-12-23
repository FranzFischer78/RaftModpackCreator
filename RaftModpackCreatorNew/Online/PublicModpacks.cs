using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ModpacksMod
{
    /// <summary>A modpack in the public Google Drive folder.</summary>
    public class PublicModpack
    {
        public string Id;
        public string FileName;
        public string Changed;

        public string DisplayName => Regex.Replace(FileName, @"\.rmod$", "", RegexOptions.IgnoreCase).Replace('-', ' ').Replace('_', ' ');

        public string Url => "https://drive.usercontent.google.com/download?id=" + Id + "&export=download&confirm=t";
    }

    public static class PublicModpacks
    {
        const string FolderId = "19aloPijaclMGJ4FFohayoYWA2U9TW6Ah";

        public const string FolderUrl = "https://drive.google.com/drive/folders/" + FolderId;

        public static async Task<List<PublicModpack>> List()
        {
            // This view of a shared folder works without an account or key.
            var html = await Web.GetText("https://drive.google.com/embeddedfolderview?id=" + FolderId);
            if (html == null)
                throw new WebException("The folder with the public modpacks can't be found.");
            return Parse(html);
        }

        public static List<PublicModpack> Parse(string html)
        {
            var modpacks = new List<PublicModpack>();
            foreach (var part in Regex.Split(html, "<div class=\"flip-entry\" id=\"entry-"))
            {
                var id = Regex.Match(part, "^([A-Za-z0-9_-]+)\"");
                var title = Regex.Match(part, "<div class=\"flip-entry-title\">([^<]*)</div>");
                if (!id.Success || !title.Success)
                    continue;
                var changed = Regex.Match(part, "<div class=\"flip-entry-last-modified\"><div>([^<]*)</div>");
                var name = WebUtility.HtmlDecode(title.Groups[1].Value).Trim();
                if (name.ToLowerInvariant().EndsWith(".rmod"))
                    modpacks.Add(new PublicModpack { Id = id.Groups[1].Value, FileName = name, Changed = WebUtility.HtmlDecode(changed.Groups[1].Value) });
            }

            return modpacks;
        }
    }
}
