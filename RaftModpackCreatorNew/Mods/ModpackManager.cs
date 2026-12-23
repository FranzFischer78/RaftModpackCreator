using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HMLLibrary;
using UnityEngine;

namespace ModpacksMod
{
    /// <summary>Creates, loads and unloads modpacks, and switches to the mods of a world.</summary>
    public class ModpackManager
    {
        class LoadedModpack
        {
            public Modpack Modpack;
            public List<ModEntry> Mods;
        }

        readonly SavedState state;
        readonly IDictionary<string, byte[]> template;
        readonly Dictionary<string, LoadedModpack> loaded = new Dictionary<string, LoadedModpack>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Mods that run because of a modpack. Mods the player started are not in here, so they stay loaded.</summary>
        readonly HashSet<string> startedByModpack = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public readonly ModInstaller Installer;

        /// <summary>The list of modpacks or their state changed.</summary>
        public event Action Changed;

        /// <summary>True while mods are being installed, loaded or unloaded.</summary>
        public bool IsBusy { get; private set; }

        public ModpackManager(SavedState state, string dataFolder, IDictionary<string, byte[]> template)
        {
            this.state = state;
            this.template = template;
            Installer = new ModInstaller(state, dataFolder);
        }

        public bool IsLoaded(string slug)
        {
            return loaded.ContainsKey(slug);
        }

        // Read once per file, because the mod list is asked for often.
        readonly Dictionary<string, KeyValuePair<DateTime, Modpack>> cache = new Dictionary<string, KeyValuePair<DateTime, Modpack>>();

        public List<Modpack> Modpacks
        {
            get
            {
                var modpacks = new List<Modpack>();
                foreach (var path in ModLibrary.ModpackFiles.Where(m => !m.modinfo.isShortcut).Select(m => m.modinfo.modFile.FullName))
                {
                    if (!File.Exists(path))
                        continue;
                    var changed = File.GetLastWriteTimeUtc(path);
                    if (!cache.TryGetValue(path, out var entry) || entry.Key != changed)
                    {
                        try
                        {
                            entry = new KeyValuePair<DateTime, Modpack>(changed, ModpackFile.Read(path));
                        }
                        catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException)
                        {
                            Debug.LogWarning("[Modpacks] " + Path.GetFileName(path) + ": " + e.Message);
                            entry = new KeyValuePair<DateTime, Modpack>(changed, null);
                        }

                        cache[path] = entry;
                    }

                    if (entry.Value != null)
                        modpacks.Add(entry.Value);
                }

                return modpacks.OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
        }

        public Modpack Find(string slug)
        {
            return Modpacks.Find(m => Slugs.Same(m.Slug, slug));
        }

        // ---- Editing ----

        /// <summary>Saves a new or changed modpack to the mods folder.</summary>
        /// <param name="original">The modpack before the changes, or null if it is new.</param>
        public Task<bool> Save(Modpack modpack, Modpack original)
        {
            return Run("Saving " + modpack.Name, async progress =>
            {
                progress.Report("Saving " + modpack.Name, 0);
                if (string.IsNullOrEmpty(modpack.Slug))
                    modpack.Slug = UnusedSlug(modpack.Name);
                var path = original?.FilePath ?? Path.Combine(ModLibrary.ModsFolder, modpack.Slug + ".rmod");
                var installed = modpack.Mods.ToDictionary(m => m.Slug, m => ModLibrary.Find(m.Slug));
                await Task.Run(() => ModpackFile.Write(modpack, path, template, mod =>
                {
                    if (installed[mod.Slug] != null)
                        return ModLibrary.ReadFile(installed[mod.Slug]);
                    var old = original?.Mods.Find(m => Slugs.Same(m.Slug, mod.Slug));
                    return old == null ? null : ModpackFile.ReadIncludedMod(original, old);
                }));
                await ModLibrary.Refresh();
                return true;
            });
        }

        public Task Duplicate(Modpack modpack)
        {
            var copy = new Modpack
            {
                Name = UnusedName(modpack.Name),
                Author = modpack.Author,
                Description = modpack.Description,
                Version = modpack.Version,
                Sharing = modpack.Sharing,
                Mods = modpack.Mods.Select(m => m.Clone()).ToList()
            };
            return Run("Copying " + modpack.Name, async progress =>
            {
                progress.Report("Copying " + modpack.Name, 0);
                copy.Slug = UnusedSlug(copy.Name);
                var path = Path.Combine(ModLibrary.ModsFolder, copy.Slug + ".rmod");
                await Task.Run(() => ModpackFile.Write(copy, path, template,
                    mod => ModpackFile.ReadIncludedMod(modpack, modpack.Mods.Find(m => Slugs.Same(m.Slug, mod.Slug)))));
                await ModLibrary.Refresh();
                return true;
            });
        }

        public async Task Delete(Modpack modpack)
        {
            if (IsLoaded(modpack.Slug) && !await Unload(modpack))
                return;
            await Run("Deleting " + modpack.Name, async progress =>
            {
                File.Delete(modpack.FilePath);
                await ModLibrary.Refresh();
                return true;
            });
        }

        /// <summary>Downloads a public modpack and adds it to the mods folder.</summary>
        /// <returns>The new modpack, or null if it didn't work.</returns>
        public async Task<Modpack> InstallPublic(PublicModpack item)
        {
            Modpack result = null;
            await Run("Getting " + item.DisplayName, async progress =>
            {
                var temporary = Path.Combine(ModLibrary.ModsFolder, "modpack-download.tmp");
                try
                {
                    File.WriteAllBytes(temporary, await Web.Download(item.Url, value => progress.Report("Downloading " + item.DisplayName, value), progress.Cancelled));
                    progress.Report("Adding " + item.DisplayName, 1);
                    var modpack = await Task.Run(() => ModpackFile.Read(temporary));
                    if (modpack == null)
                        throw new InvalidDataException("This file isn't a modpack.");

                    var existing = Find(modpack.Slug);
                    if (existing != null && (existing.Name != modpack.Name || existing.Author != modpack.Author))
                    {
                        modpack.Slug = UnusedSlug(modpack.Name);
                        existing = null;
                    }

                    // Written again instead of copied, so the starter code inside always comes from this mod.
                    var path = existing?.FilePath ?? Path.Combine(ModLibrary.ModsFolder, modpack.Slug + ".rmod");
                    var wasDamaged = modpack.IsDamaged;
                    var source = new Modpack { FilePath = temporary, Mods = modpack.Mods };
                    await Task.Run(() => ModpackFile.Write(modpack, path, template,
                        mod => ModpackFile.ReadIncludedMod(source, source.Mods.Find(m => m.Slug == mod.Slug))));
                    await ModLibrary.Refresh();
                    modpack.IsDamaged = wasDamaged;
                    result = modpack;
                }
                finally
                {
                    File.Delete(temporary);
                }

                return true;
            });
            return result;
        }

        string UnusedSlug(string name)
        {
            var text = Slugs.FromName(name);
            var slug = "modpack-" + (text.Length > 0 ? text : Guid.NewGuid().ToString("N").Substring(0, 8));
            var result = slug;
            for (var i = 2; Find(result) != null || File.Exists(Path.Combine(ModLibrary.ModsFolder, result + ".rmod")); i++)
                result = slug + "-" + i;
            return result;
        }

        string UnusedName(string name)
        {
            var result = name + " copy";
            for (var i = 2; Modpacks.Any(m => Slugs.Same(m.Name, result)); i++)
                result = name + " copy " + i;
            return result;
        }

        // ---- Loading ----

        /// <returns>True if the modpack is loaded or will be after a restart.</returns>
        public Task<bool> Load(Modpack modpack)
        {
            return Run("Loading " + modpack.Name, async progress =>
            {
                if (IsLoaded(modpack.Slug))
                    return true;
                if (!RAPI.IsCurrentSceneMainMenu())
                {
                    await Dialogs.Ask("Not during a game", "Go back to the main menu to load or unload modpacks.", null, "OK");
                    return false;
                }

                var runningBefore = ModLibrary.Running.Select(ModLibrary.SlugOf).ToList();
                StartResult start = null;
                try
                {
                    start = await Start(modpack.Mods, modpack, false, true, progress);
                }
                finally
                {
                    if (start == null)
                        await UnloadAllExcept(runningBefore);
                }

                if (start == null)
                    return false;

                foreach (var mod in modpack.Mods.Where(m => !runningBefore.Contains(m.Slug, StringComparer.OrdinalIgnoreCase)))
                    startedByModpack.Add(mod.Slug);
                loaded[modpack.Slug] = new LoadedModpack { Modpack = modpack, Mods = modpack.Mods.ToList() };

                var hasPermanentMods = modpack.Mods.Any(m => state.PermanentMods.Contains(m.Slug, StringComparer.OrdinalIgnoreCase));
                if ((hasPermanentMods || start.NeedsRestart.Count > 0) && !state.KeepLoaded.Contains(modpack.Slug))
                    state.KeepLoaded.Add(modpack.Slug);
                state.Save();

                // Shows the modpack as running in the loader's own mod list. A 1.3 file would run its own old code instead.
                if (!modpack.IsLegacy)
                    await ModLibrary.LoadModpackFile(modpack.FilePath);

                progress.Close();
                if (start.NeedsRestart.Count > 0)
                    await AskForRestart("These mods can only be started together with Raft:", start.NeedsRestart);
                return true;
            });
        }

        public Task<bool> Unload(Modpack modpack)
        {
            return Run("Unloading " + modpack.Name, async progress =>
            {
                if (!loaded.TryGetValue(modpack.Slug, out var current))
                    return true;
                if (!RAPI.IsCurrentSceneMainMenu())
                {
                    await Dialogs.Ask("Not during a game", "Go back to the main menu to load or unload modpacks.", null, "OK");
                    return false;
                }

                loaded.Remove(modpack.Slug);
                state.KeepLoaded.RemoveAll(s => Slugs.Same(s, modpack.Slug));

                var stuck = new List<string>();
                var needsRestart = new List<string>();
                var unneeded = current.Mods.Where(m => !loaded.Values.Any(l => l.Mods.Any(o => Slugs.Same(o.Slug, m.Slug)))).ToList();

                // Backwards, so mods that others build on go last.
                for (var i = unneeded.Count - 1; i >= 0; i--)
                {
                    var mod = unneeded[i];
                    progress.Report("Unloading " + mod.DisplayName, 1 - (float)(i + 1) / unneeded.Count);
                    var installed = ModLibrary.Find(mod.Slug);
                    if (installed != null && installed.jsonmodinfo.isModPermanent)
                    {
                        if (state.PermanentMods.Contains(mod.Slug, StringComparer.OrdinalIgnoreCase) && Installer.TurnOff(mod.Slug) && ModLibrary.IsRunning(installed))
                            needsRestart.Add(mod.DisplayName);
                    }
                    else if (startedByModpack.Contains(mod.Slug) && !await ModLibrary.Unload(mod.Slug))
                        stuck.Add(mod.DisplayName);

                    startedByModpack.Remove(mod.Slug);
                }

                state.Save();
                await ModLibrary.UnloadModpackFile(modpack.FilePath);
                progress.Close();
                if (stuck.Count > 0)
                    await Dialogs.Ask("Still loaded", "These mods can't be unloaded right now:", stuck, "OK");
                if (needsRestart.Count > 0)
                    await AskForRestart("These mods keep running until Raft is restarted:", needsRestart);
                return true;
            });
        }

        /// <summary>Loads the modpacks again that were loaded when Raft was closed and contain permanent mods.</summary>
        public async Task Restore()
        {
            await ModLibrary.WhenReady();
            foreach (var slug in state.KeepLoaded.ToList())
            {
                var modpack = Find(slug);
                if (modpack == null)
                {
                    state.KeepLoaded.Remove(slug);
                    state.Save();
                }
                else
                    await Load(modpack);
            }
        }

        // ---- The loader's own mod list ----

        /// <summary>The player pressed Load on a modpack in the loader's mod list.</summary>
        public async void OnModpackFileLoaded(string fileName)
        {
            try
            {
                var modpack = Modpacks.Find(m => Slugs.Same(Path.GetFileName(m.FilePath), fileName));
                if (modpack == null || IsLoaded(modpack.Slug))
                    return;
                if (!await Load(modpack))
                    await ModLibrary.UnloadModpackFile(modpack.FilePath);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        /// <summary>The player pressed Unload on a modpack in the loader's mod list.</summary>
        public async void OnModpackFileUnloaded(string fileName)
        {
            try
            {
                var modpack = loaded.Values.Select(l => l.Modpack).FirstOrDefault(m => Slugs.Same(Path.GetFileName(m.FilePath), fileName));
                if (modpack != null && !await Unload(modpack))
                    await ModLibrary.LoadModpackFile(modpack.FilePath);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        // ---- Worlds and servers ----

        /// <summary>Loads these mods and unloads all others.</summary>
        /// <param name="turnedOff">Permanent mods that must not run.</param>
        /// <returns>False if the player cancelled or has to restart first.</returns>
        public Task<bool> SwitchTo(IList<ModEntry> mods, IList<string> turnedOff, Modpack source)
        {
            return Run("Preparing your mods", async progress =>
            {
                var runningBefore = ModLibrary.Running.Select(ModLibrary.SlugOf).ToList();
                var start = await Start(mods, source, false, true, progress);
                if (start == null)
                    return false;

                var needsRestart = start.NeedsRestart;
                var stuck = new List<string>();
                foreach (var mod in ModLibrary.Running.AsEnumerable().Reverse().ToList())
                {
                    var slug = ModLibrary.SlugOf(mod);
                    if (mods.Any(m => Slugs.Same(m.Slug, slug)))
                        continue;
                    var name = ModLibrary.ToEntry(mod).DisplayName;
                    if (mod.jsonmodinfo.isModPermanent)
                    {
                        if (turnedOff.Any(s => Slugs.Same(s, slug)) && Installer.TurnOff(slug))
                            needsRestart.Add(name + "  (off)");
                        continue;
                    }

                    progress.Report("Unloading " + name, 1);
                    if (!await ModLibrary.Unload(slug))
                        stuck.Add(name);
                    startedByModpack.Remove(slug);
                }

                // Modpacks that lost some of their mods don't count as loaded anymore.
                foreach (var entry in loaded.Values.Where(l => l.Mods.Any(m => !mods.Any(o => Slugs.Same(o.Slug, m.Slug)))).ToList())
                {
                    loaded.Remove(entry.Modpack.Slug);
                    await ModLibrary.UnloadModpackFile(entry.Modpack.FilePath);
                }

                // The modpack of the world counts as loaded, so the player can unload it in the menu later.
                if (source != null && !IsLoaded(source.Slug))
                {
                    foreach (var mod in mods.Where(m => !runningBefore.Contains(m.Slug, StringComparer.OrdinalIgnoreCase)))
                        startedByModpack.Add(mod.Slug);
                    loaded[source.Slug] = new LoadedModpack { Modpack = source, Mods = mods.ToList() };
                    if (!source.IsLegacy)
                        await ModLibrary.LoadModpackFile(source.FilePath);
                }

                progress.Close();
                if (needsRestart.Count > 0)
                {
                    await AskForRestart("These mods can only be switched while Raft is closed. Load the world again after the restart.", needsRestart);
                    return false;
                }

                return stuck.Count == 0
                    || await Dialogs.Ask("Still loaded", "These mods don't belong to this world but can't be unloaded right now:", stuck, "Play anyway", "Cancel") == 0;
            });
        }

        /// <summary>Installs and loads mods without touching the others.</summary>
        /// <param name="exact">Only accept exactly the listed versions, and only succeed if all of them run.</param>
        /// <param name="askFirst">Ask before installing. Not needed if the player has already agreed.</param>
        public Task<bool> LoadMods(IList<ModEntry> mods, bool exact, bool askFirst)
        {
            return Run("Preparing your mods", async progress =>
            {
                var start = await Start(mods, null, exact, askFirst, progress);
                progress.Close();
                if (start == null)
                    return false;
                if (start.NeedsRestart.Count == 0)
                    return start.Complete || !exact;
                await AskForRestart("These mods can only be started together with Raft:", start.NeedsRestart);
                return false;
            });
        }

        class StartResult
        {
            public readonly List<string> NeedsRestart = new List<string>();
            public bool Complete = true;
        }

        /// <summary>Installs what is missing, then loads the mods in order. Returns null if the player cancelled.</summary>
        async Task<StartResult> Start(IList<ModEntry> mods, Modpack source, bool exact, bool askFirst, IProgress progress)
        {
            await ModLibrary.WhenReady();
            var result = new StartResult();
            var failed = new List<string>();

            var needs = Installer.FindNeeds(mods, exact);
            if (needs.Count > 0)
            {
                var answer = !askFirst ? 0 : await Dialogs.Ask(needs.Count == 1 ? "Install 1 mod?" : "Install " + needs.Count + " mods?",
                    "These mods are missing or too old. Mods are programs, so only install modpacks from people you trust.",
                    needs.Select(n => n.ToString()).ToList(), "Install", "Cancel");
                if (answer != 0)
                    return null;
                failed.AddRange((await Installer.Install(needs, source, exact, progress)).Failed);
            }

            await Installer.TurnOn(mods);

            for (var i = 0; i < mods.Count; i++)
            {
                var mod = mods[i];
                progress.Cancelled.ThrowIfCancellationRequested();
                progress.Report("Loading " + mod.DisplayName, (float)i / mods.Count);
                var installed = ModLibrary.Find(mod.Slug);
                if (installed == null)
                    continue;

                var waitsForUpdate = state.PendingMoves.Any(m => Slugs.Same(m.To, installed.modinfo.modFile.FullName));
                if (waitsForUpdate || installed.jsonmodinfo.isModPermanent && !ModLibrary.IsRunning(installed))
                {
                    if (installed.modinfo.modState == ModInfo.ModStateEnum.errored)
                        failed.Add(mod.DisplayName + ": It has an error and doesn't start.");
                    else
                        result.NeedsRestart.Add(mod.DisplayName);
                }
                else if (!await ModLibrary.Load(mod.Slug))
                    failed.Add(mod.DisplayName + ": It has an error and doesn't start.");
            }

            result.Complete = failed.Count == 0;
            if (failed.Count > 0)
            {
                var answer = await Dialogs.Ask("Some mods don't work", "Everything else is ready.", failed, "Continue", "Cancel");
                if (answer != 0)
                    return null;
            }

            return result;
        }

        async Task UnloadAllExcept(ICollection<string> slugs)
        {
            foreach (var slug in ModLibrary.Running.Where(m => !m.jsonmodinfo.isModPermanent).Select(ModLibrary.SlugOf).ToList())
            {
                if (!slugs.Contains(slug, StringComparer.OrdinalIgnoreCase))
                    await ModLibrary.Unload(slug);
            }
        }

        async Task AskForRestart(string message, List<string> mods)
        {
            if (await Dialogs.Ask("Restart Raft", message, mods, "Restart now", "Later") != 0)
                return;

            try
            {
                GameRestart.Prepare();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                await Dialogs.Ask("Can't restart Raft", "Please close Raft and start it again yourself.", null, "OK");
                return;
            }

            state.RunMoves(text => Debug.LogWarning("[Modpacks] " + text));
            Application.Quit();
        }

        /// <summary>Runs one task at a time and shows its progress and errors.</summary>
        async Task<bool> Run(string title, Func<ProgressDialog, Task<bool>> action)
        {
            if (IsBusy)
            {
                await Dialogs.Ask("One moment", "Another change to your mods isn't finished yet.", null, "OK");
                return false;
            }

            IsBusy = true;
            var progress = Dialogs.ShowProgress(title);
            try
            {
                return await action(progress);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception e)
            {
                progress.Close();
                var expected = e is WebException || e is InvalidDataException || e is IOException || e is UnauthorizedAccessException;
                if (!expected)
                    Debug.LogException(e);
                await Dialogs.Ask("That didn't work", expected ? e.Message : "Something unexpected happened. The console (F10) has the details.", null, "OK");
                return false;
            }
            finally
            {
                progress.Close();
                IsBusy = false;
                Changed?.Invoke();
            }
        }
    }
}
