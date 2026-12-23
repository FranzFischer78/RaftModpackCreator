using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace ModpacksMod
{
    public class WorldProfile
    {
        [JsonProperty("modpack", NullValueHandling = NullValueHandling.Ignore)] public string Modpack;

        /// <summary>Use exactly these mods. Null if the player didn't pick any.</summary>
        [JsonProperty("mods", NullValueHandling = NullValueHandling.Ignore)] public List<ModEntry> Mods;

        /// <summary>Permanent mods that must not run in this world.</summary>
        [JsonProperty("turnedOff")] public List<string> TurnedOff = new List<string>();

        /// <summary>The mods that ran the last time the world was played.</summary>
        [JsonProperty("lastUsed")] public List<ModEntry> LastUsed = new List<ModEntry>();

        [JsonIgnore] public bool HasChoice => Modpack != null || Mods != null;
    }

    /// <summary>A file that can only be moved while Raft is closed, because the mod in it is running.</summary>
    public class PendingMove
    {
        [JsonProperty("from")] public string From;
        [JsonProperty("to")] public string To;
    }

    public class SavedState
    {
        [JsonProperty("worlds")]
        public Dictionary<string, WorldProfile> Worlds = new Dictionary<string, WorldProfile>();

        /// <summary>Modpacks to load once at the next start, because the player pressed "Restart now".</summary>
        [JsonProperty("loadAfterRestart")] public List<string> LoadAfterRestart = new List<string>();

        /// <summary>Permanent mods that were installed or turned on by a modpack or world.</summary>
        [JsonProperty("permanentMods")] public List<string> PermanentMods = new List<string>();

        /// <summary>The settings in a modpack that the player has already been asked about: "modpack/mod" and a checksum.</summary>
        [JsonProperty("answeredSettings")] public Dictionary<string, string> AnsweredSettings = new Dictionary<string, string>();

        /// <summary>The player's own settings from before a modpack changed them, for each modpack.</summary>
        [JsonProperty("ownSettings")] public Dictionary<string, List<ModEntry>> OwnSettings = new Dictionary<string, List<ModEntry>>();

        [JsonProperty("pendingMoves")] public List<PendingMove> PendingMoves = new List<PendingMove>();

        string path;

        public static SavedState Load(string path, Action<string> warn)
        {
            SavedState state = null;
            if (File.Exists(path))
            {
                try
                {
                    state = JsonConvert.DeserializeObject<SavedState>(File.ReadAllText(path), ModpackFile.JsonSettings);
                }
                catch (Exception e) when (e is JsonException || e is IOException)
                {
                    // Keep the broken file, so world profiles can be repaired by hand.
                    var backup = path + ".broken";
                    File.Copy(path, backup, true);
                    warn("The saved settings can't be read and were reset. The old file is " + backup + "\n" + e.Message);
                }
            }

            state = state ?? new SavedState();
            state.path = path;
            state.Worlds = new Dictionary<string, WorldProfile>(
                (state.Worlds ?? new Dictionary<string, WorldProfile>())
                    .Where(w => w.Value != null).GroupBy(w => w.Key.ToLowerInvariant()).ToDictionary(g => g.First().Key, g => g.First().Value),
                StringComparer.OrdinalIgnoreCase);
            return state;
        }

        public void Save()
        {
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonConvert.SerializeObject(this, Formatting.Indented));
            if (File.Exists(path))
                File.Delete(path);
            File.Move(temporary, path);
        }

        public void AddMove(string from, string to)
        {
            CancelMoves(from, to);
            PendingMoves.Add(new PendingMove { From = from, To = to });
        }

        /// <summary>Forgets planned moves that touch one of these files.</summary>
        /// <returns>True if there were any.</returns>
        public bool CancelMoves(params string[] files)
        {
            return PendingMoves.RemoveAll(m => files.Any(f => Slugs.Same(f, m.From) || Slugs.Same(f, m.To))) > 0;
        }

        /// <summary>Moves the waiting files. Called when Raft closes.</summary>
        public void RunMoves(Action<string> warn)
        {
            foreach (var move in PendingMoves.ToList())
            {
                try
                {
                    if (File.Exists(move.From))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(move.To));
                        File.Copy(move.From, move.To, true);
                        File.Delete(move.From);
                    }

                    PendingMoves.Remove(move);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    warn("Couldn't move " + move.From + ": " + e.Message);
                }
            }

            Save();
        }
    }
}
