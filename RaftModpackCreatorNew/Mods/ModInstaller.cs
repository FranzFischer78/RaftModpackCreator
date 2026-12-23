using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ModpacksMod
{
    /// <summary>A mod that has to be installed or updated first.</summary>
    public class ModNeed
    {
        public ModEntry Mod;

        /// <summary>Null if the mod isn't installed at all.</summary>
        public string InstalledVersion;

        public override string ToString()
        {
            var text = Mod.DisplayName + (string.IsNullOrEmpty(Mod.Version) ? "" : " " + Mod.Version);
            return InstalledVersion == null ? text : text + "  (you have " + InstalledVersion + ")";
        }
    }

    public class InstallResult
    {
        /// <summary>One line for each mod that couldn't be installed, with the reason.</summary>
        public readonly List<string> Failed = new List<string>();

        public bool NeedsRestart;
    }

    /// <summary>Puts mods into the mods folder and takes permanent ones out again.</summary>
    public class ModInstaller
    {
        readonly SavedState state;
        readonly string turnedOffFolder;
        readonly string waitingFolder;

        public ModInstaller(SavedState state, string dataFolder)
        {
            this.state = state;
            turnedOffFolder = Path.Combine(Path.GetFullPath(dataFolder), "turned-off");
            waitingFolder = Path.Combine(Path.GetFullPath(dataFolder), "waiting");
        }

        /// <param name="exact">Every player on a server needs the same version, so newer ones don't count.</param>
        public List<ModNeed> FindNeeds(IEnumerable<ModEntry> mods, bool exact = false)
        {
            var needs = new List<ModNeed>();
            foreach (var mod in mods)
            {
                var installed = ModLibrary.Find(mod.Slug);
                if (installed == null)
                {
                    // A turned off mod comes back without asking or downloading.
                    if (FindTurnedOff(mod, exact) == null)
                        needs.Add(new ModNeed { Mod = mod });
                    continue;
                }

                var version = installed.jsonmodinfo.version;
                var isGoodEnough = string.IsNullOrEmpty(mod.Version)
                    || (exact ? version == mod.Version : !Versions.IsOlder(version, mod.Version));
                if (!isGoodEnough && !installed.modinfo.isShortcut)
                    needs.Add(new ModNeed { Mod = mod, InstalledVersion = version });
            }

            return needs;
        }

        /// <param name="source">The modpack the mods come from, if any. Its file can contain them.</param>
        public async Task<InstallResult> Install(IList<ModNeed> needs, Modpack source, bool exact, IProgress progress)
        {
            var result = new InstallResult();
            for (var i = 0; i < needs.Count; i++)
            {
                var mod = needs[i].Mod;
                var index = i;
                progress.Report("Getting " + mod.DisplayName, (float)index / needs.Count);
                try
                {
                    var data = await GetFile(mod, source, exact,
                        value => progress.Report("Getting " + mod.DisplayName, (index + value) / needs.Count), progress.Cancelled);
                    result.NeedsRestart |= await Place(mod, data);
                }
                catch (Exception e) when (e is WebException || e is InvalidDataException || e is IOException || e is UnauthorizedAccessException)
                {
                    result.Failed.Add(mod.DisplayName + ": " + e.Message);
                }
            }

            await ModLibrary.Refresh();
            return result;
        }

        /// <summary>Puts turned off mods back into the mods folder.</summary>
        /// <returns>True if at least one came back.</returns>
        public async Task<bool> TurnOn(IEnumerable<ModEntry> mods)
        {
            var changed = false;
            foreach (var mod in mods)
            {
                var installed = ModLibrary.Find(mod.Slug);
                if (installed != null)
                {
                    // It was going to be turned off when Raft closes.
                    state.CancelMoves(TurnedOffPath(installed.modinfo.modFile.Name));
                    continue;
                }

                var file = FindTurnedOff(mod, false);
                if (file == null)
                    continue;
                var target = Path.Combine(ModLibrary.ModsFolder, Path.GetFileName(file));
                state.CancelMoves(file);
                File.Copy(file, target, true);
                File.Delete(file);
                Remember(mod.Slug);
                changed = true;
            }

            state.Save();
            if (changed)
                await ModLibrary.Refresh();
            return changed;
        }

        /// <summary>Takes a permanent mod out of the mods folder as soon as Raft closes.</summary>
        public bool TurnOff(string slug)
        {
            var mod = ModLibrary.Find(slug);
            if (mod == null || mod.modinfo.isShortcut)
                return false;
            state.AddMove(mod.modinfo.modFile.FullName, TurnedOffPath(mod.modinfo.modFile.Name));
            state.PermanentMods.RemoveAll(s => Slugs.Same(s, slug));
            state.Save();
            return true;
        }

        /// <summary>The mods that were turned off for a world or by unloading a modpack.</summary>
        public List<ModEntry> TurnedOffMods()
        {
            if (!Directory.Exists(turnedOffFolder))
                return new List<ModEntry>();
            return Directory.GetFiles(turnedOffFolder, "*.rmod")
                .Select(file => ReadTurnedOff(file))
                .Where(mod => mod != null)
                .ToList();
        }

        string TurnedOffPath(string fileName)
        {
            return Path.Combine(turnedOffFolder, fileName);
        }

        string FindTurnedOff(ModEntry mod, bool exact)
        {
            if (!Directory.Exists(turnedOffFolder))
                return null;
            return Directory.GetFiles(turnedOffFolder, "*.rmod").FirstOrDefault(file =>
            {
                var found = ReadTurnedOff(file);
                return found != null && Slugs.Same(found.Slug, mod.Slug)
                    && (string.IsNullOrEmpty(mod.Version) || (exact ? found.Version == mod.Version : !Versions.IsOlder(found.Version, mod.Version)));
            });
        }

        static ModEntry ReadTurnedOff(string file)
        {
            var mod = ModpackFile.ReadModInfo(File.ReadAllBytes(file));
            if (mod != null && mod.Slug == null)
                mod.Slug = Path.GetFileNameWithoutExtension(file).ToLowerInvariant().Replace("modinstaller.", "");
            return mod;
        }

        static async Task<byte[]> GetFile(ModEntry mod, Modpack source, bool exact, Action<float> progress, CancellationToken cancel)
        {
            var included = source == null ? null : ModpackFile.ReadIncludedMod(source, mod);
            if (included != null && !string.IsNullOrEmpty(mod.Version))
                return included;

            OnlineVersion version;
            try
            {
                var online = await RaftModding.Find(mod.Slug);
                version = online?.Pick(mod.Version, exact);
                if (version == null && included == null)
                {
                    throw new WebException(online == null
                        ? "It isn't on RaftModding, so it has to be installed by hand."
                        : "Version " + mod.Version + " isn't on RaftModding.");
                }
            }
            catch (WebException) when (included != null)
            {
                return included;
            }

            if (version == null)
                return included;

            var data = await Web.Download(version.Url, progress, cancel);
            if (version.Sha256 != null && !Slugs.Same(ModpackFile.Sha256(data), version.Sha256))
                throw new WebException("The download was damaged. Try again.");
            var info = ModpackFile.ReadModInfo(data);
            if (info == null)
                throw new WebException("The download isn't a working mod.");
            mod.Permanent = info.Permanent;
            return data;
        }

        /// <returns>True if the mod can only be replaced after a restart.</returns>
        async Task<bool> Place(ModEntry mod, byte[] data)
        {
            var installed = ModLibrary.Find(mod.Slug);
            var target = installed == null ? ModLibrary.PathForNewMod(mod.Slug) : installed.modinfo.modFile.FullName;
            state.CancelMoves(target);

            if (installed != null && ModLibrary.IsRunning(installed))
            {
                if (installed.jsonmodinfo.isModPermanent)
                {
                    Directory.CreateDirectory(waitingFolder);
                    var waiting = Path.Combine(waitingFolder, Path.GetFileName(target));
                    File.WriteAllBytes(waiting, data);
                    state.AddMove(waiting, target);
                    state.Save();
                    return true;
                }

                if (!await ModLibrary.Unload(mod.Slug))
                    throw new IOException("It can't be unloaded right now.");
            }

            File.WriteAllBytes(target + ".tmp", data);
            if (File.Exists(target))
                File.Delete(target);
            File.Move(target + ".tmp", target);

            if (mod.Permanent && installed == null)
                Remember(mod.Slug);
            state.Save();
            return false;
        }

        void Remember(string slug)
        {
            if (!state.PermanentMods.Any(s => Slugs.Same(s, slug)))
                state.PermanentMods.Add(slug);
        }
    }
}
