using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using HMLLibrary;
using UnityEngine;

namespace ModpacksMod
{
    /// <summary>The installed mods. All access to the loader's mod list goes through here.</summary>
    public static class ModLibrary
    {
        const float LoadTimeout = 120;
        const float UnloadTimeout = 5;
        const string InstallerPrefix = "modinstaller.";

        public static string ModsFolder => Path.GetFullPath(HLib.path_modsFolder);

        static bool IsReady => ModManagerPage.initialized && ModManagerPage.canRefreshModlist;

        /// <summary>Every installed mod except this one and the modpacks.</summary>
        public static List<ModData> Installed => ModManagerPage.modList
            .Where(m => m?.jsonmodinfo != null && !IsModpack(m) && !Slugs.Same(SlugOf(m), Slugs.ThisMod)).ToList();

        public static List<ModData> Running => Installed.Where(IsRunning).ToList();

        public static List<ModData> ModpackFiles => ModManagerPage.modList
            .Where(m => m?.jsonmodinfo != null && IsModpack(m)).ToList();

        public static bool IsRunning(ModData mod)
        {
            return mod.modinfo.modState == ModInfo.ModStateEnum.running;
        }

        static bool IsModpack(ModData mod)
        {
            var files = mod.modinfo.modFiles;
            return files.ContainsKey("modpack.json") || files.ContainsKey("data.txt") && files.ContainsKey("Modpacks.cs");
        }

        /// <summary>The name of the mod on RaftModding. Some old mods only have it in their file name.</summary>
        public static string SlugOf(ModData mod)
        {
            var file = mod.modinfo.modFile.Name.ToLowerInvariant();
            if (Slugs.FromUpdateUrl(mod.jsonmodinfo.updateUrl) == null && file.StartsWith(InstallerPrefix) && file.EndsWith(".rmod")
                && mod.jsonmodinfo.slug == HUtils.GenerateSlug(mod.jsonmodinfo.name + " " + mod.jsonmodinfo.author))
            {
                var slug = file.Substring(InstallerPrefix.Length, file.Length - InstallerPrefix.Length - ".rmod".Length);
                if (Slugs.IsValid(slug))
                    return slug;
            }

            return mod.jsonmodinfo.slug;
        }

        public static ModData Find(string slug)
        {
            var matches = Installed.Where(m => Slugs.Same(SlugOf(m), slug)).ToList();
            return matches.Find(IsRunning) ?? matches.FirstOrDefault();
        }

        public static ModEntry ToEntry(ModData mod)
        {
            return new ModEntry
            {
                Slug = SlugOf(mod),
                Name = HUtils.StripRichText(mod.jsonmodinfo.name),
                Version = mod.jsonmodinfo.version,
                Permanent = mod.jsonmodinfo.isModPermanent
            };
        }

        /// <summary>Where a newly installed mod goes. The website's installer uses the same name, so updates replace it.</summary>
        public static string PathForNewMod(string slug)
        {
            return Path.Combine(ModsFolder, InstallerPrefix + slug + ".rmod");
        }

        /// <summary>Waits until the loader isn't reading the mods folder anymore.</summary>
        public static async Task WhenReady()
        {
            while (!IsReady)
                await Task.Yield();
        }

        /// <summary>Reads the mods folder again.</summary>
        public static async Task Refresh()
        {
            await WhenReady();
            await ModManagerPage.RefreshMods();
        }

        public static Task<bool> Load(string slug)
        {
            return Load(() => Find(slug));
        }

        public static Task<bool> LoadModpackFile(string path)
        {
            return Load(() => FindModpackFile(path));
        }

        public static Task<bool> Unload(string slug)
        {
            return Unload(() => Find(slug));
        }

        public static Task<bool> UnloadModpackFile(string path)
        {
            return Unload(() => FindModpackFile(path));
        }

        static ModData FindModpackFile(string path)
        {
            return ModpackFiles.Find(m => Slugs.Same(m.modinfo.modFile.Name, Path.GetFileName(path)));
        }

        // The loader doesn't report when it is done, so watch the state of the mod. It can replace the ModData while loading.
        static async Task<bool> Load(Func<ModData> find)
        {
            await WhenReady();
            var mod = find();
            if (mod == null)
                return false;
            if (IsRunning(mod))
                return true;
            if (HLib.CanLoadMod != null && !HLib.CanLoadMod(mod))
                return false;

            if (mod.modinfo.modState == ModInfo.ModStateEnum.errored)
                mod.modinfo.modState = ModInfo.ModStateEnum.idle;
            mod.modinfo.modHandler.LoadMod(mod);

            var start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < LoadTimeout)
            {
                await Task.Yield();
                mod = IsReady ? find() : null;
                if (mod == null)
                    continue;
                if (IsRunning(mod))
                    return true;
                if (mod.modinfo.modState == ModInfo.ModStateEnum.errored)
                    return false;
            }

            return false;
        }

        static async Task<bool> Unload(Func<ModData> find)
        {
            await WhenReady();
            var mod = find();
            if (mod == null || !IsRunning(mod))
                return true;
            if (mod.jsonmodinfo.isModPermanent)
                return false;
            mod.modinfo.modHandler.UnloadMod(mod);

            var start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < UnloadTimeout)
            {
                await Task.Yield();
                mod = IsReady ? find() : null;
                if (mod != null && !IsRunning(mod))
                    return true;
            }

            return false;
        }

        /// <summary>The .rmod file of an installed mod. Mods that are linked as a folder are packed first.</summary>
        public static byte[] ReadFile(ModData mod)
        {
            if (!mod.modinfo.isShortcut)
                return File.ReadAllBytes(mod.modinfo.modFile.FullName);

            using (var memory = new MemoryStream())
            {
                using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
                {
                    foreach (var file in mod.modinfo.modFiles)
                    {
                        using (var stream = zip.CreateEntry(file.Key).Open())
                            stream.Write(file.Value, 0, file.Value.Length);
                    }
                }

                return memory.ToArray();
            }
        }
    }
}
