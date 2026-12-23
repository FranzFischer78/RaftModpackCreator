using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace ModpacksMod
{
    /// <summary>The mods a world uses.</summary>
    public class WorldProfile
    {
        /// <summary>Use the mods of this modpack.</summary>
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

    /// <summary>Everything the mod remembers between sessions.</summary>
    public class SavedState
    {
        [JsonProperty("worlds")]
        public Dictionary<string, WorldProfile> Worlds = new Dictionary<string, WorldProfile>();

        /// <summary>
        /// Loaded modpacks with permanent mods. Their permanent mods start with Raft, so the rest has to as well.
        /// </summary>
        [JsonProperty("keepLoaded")] public List<string> KeepLoaded = new List<string>();

        /// <summary>Permanent mods that were installed or turned on by a modpack or world.</summary>
        [JsonProperty("permanentMods")] public List<string> PermanentMods = new List<string>();

        [JsonProperty("pendingMoves")] public List<PendingMove> PendingMoves = new List<PendingMove>();

        string path;

        public static SavedState Load(string path, Action<string> warn)
        {
            SavedState state = null;
            if (File.Exists(path))
            {
                try
                {
                    state = JsonConvert.DeserializeObject<SavedState>(File.ReadAllText(path));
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
        public void CancelMoves(params string[] files)
        {
            PendingMoves.RemoveAll(m => files.Any(f => Slugs.Same(f, m.From) || Slugs.Same(f, m.To)));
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
