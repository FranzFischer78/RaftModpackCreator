using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using HMLLibrary;
using ModpacksMod;
using RaftModLoader;
using Steamworks;
using UnityEngine;
using Debug = UnityEngine.Debug;

public class Modpacks : Mod, IModpacksActions
{
    const string HarmonyId = "com.franzfischer78.modpacks";
    const string BundleName = "modpacks_ui.assets";

    /// <summary>Extra Settings API looks for this field to find the functions it fills in.</summary>
    static Type ExtraSettingsAPI_Settings = typeof(ExtraSettings);

    static Modpacks instance;

    SavedState state;
    ModpackManager manager;
    Interface content;
    LoaderPage page;
    AssetBundle bundle;
    Harmony harmony;

    public static WorldStart World { get; private set; }

    public static ServerJoin Server { get; private set; }

    /// <summary>True while a dialog or the world window covers the menus.</summary>
    public static bool IsWindowOpen => instance != null && instance.content != null && instance.content.IsWindowOpen;

    public IEnumerator Start()
    {
        instance = this;
        state = SavedState.Load(Path.Combine(DataFolder, "settings.json"), Warn);
        manager = new ModpackManager(state, DataFolder, new Dictionary<string, byte[]>
        {
            { "Modpack.cs", GetEmbeddedFileBytes("ModpackTemplate/Modpack.cs.txt") },
            { "icon.png", GetEmbeddedFileBytes("ModpackTemplate/icon.png") },
            { "banner.jpg", GetEmbeddedFileBytes("ModpackTemplate/banner.jpg") }
        });
        World = new WorldStart(state, manager);
        Server = new ServerJoin(manager);

        while (!MainMenu.initialized)
            yield return null;

        bundle = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.name == BundleName);
        if (bundle == null)
        {
            var request = AssetBundle.LoadFromMemoryAsync(GetEmbeddedFileBytes("Assets/" + BundleName));
            yield return request;
            bundle = request.assetBundle;
        }

        GameSkin.Load();
        content = Interface.Create(transform, bundle, this);
        page = LoaderPage.Create(content);
        manager.Changed += content.Page.Refresh;

        harmony = new Harmony(HarmonyId);
        harmony.PatchAll(typeof(Modpacks).Assembly);

        var loading = manager.ContinueAfterRestart();
        while (!loading.IsCompleted)
            yield return null;
        if (loading.IsFaulted)
            Debug.LogException(loading.Exception);
        content.Page.Refresh();
        Log("Ready.");
    }

    public void OnModUnload()
    {
        harmony?.UnpatchAll(HarmonyId);
        WorldButtons.RemoveAll();
        if (page != null)
            page.Remove();
        if (bundle != null)
            bundle.Unload(true);
        instance = null;
    }

    public void OnApplicationQuit()
    {
        state?.RunMoves(Warn);
    }

    public override void WorldEvent_WorldSaved()
    {
        if (Raft_Network.IsHost)
            World.RememberMods();
    }

    public override void Event_ReturnToMainMenu()
    {
        World?.OnLeave();
    }

    static void Warn(string text)
    {
        Debug.LogWarning("[Modpacks] " + text);
    }

    // Called by the code inside modpack files, see ModpackTemplate/Modpack.cs.txt

    public void OnModpackFileLoaded(string fileName)
    {
        manager.OnModpackFileLoaded(fileName);
    }

    public void OnModpackFileUnloaded(string fileName)
    {
        manager.OnModpackFileUnloaded(fileName);
    }

    public static void OpenWorldMods(string world, WorldProfile profile, Action<WorldProfile> save)
    {
        var mods = profile.Mods ?? ModLibrary.Running.Select(ModLibrary.ToEntry).ToList();
        instance.content.OpenWorldMods(world, profile, instance.manager.Modpacks, instance.ChoicesFor(mods), save);
    }

    List<ModChoice> ChoicesFor(List<ModEntry> selected)
    {
        var choices = new List<ModChoice>();
        foreach (var mod in ModLibrary.Installed)
        {
            var entry = ModLibrary.ToEntry(mod);
            Add(entry, entry.Permanent ? "Always on" : null);
        }

        foreach (var mod in manager.Installer.TurnedOffMods())
            Add(mod, "Turned off");
        foreach (var mod in selected)
            Add(mod, "Not installed");
        return choices;

        void Add(ModEntry mod, string note)
        {
            if (choices.All(c => !Slugs.Same(c.Mod.Slug, mod.Slug)))
                choices.Add(new ModChoice { Mod = mod, Note = note, Selected = selected.Any(s => Slugs.Same(s.Slug, mod.Slug)) });
        }
    }

    List<Modpack> IModpacksActions.Modpacks => manager.Modpacks;

    string IModpacksActions.PlayerName => SteamFriends.GetPersonaName();

    bool IModpacksActions.CanLoad => RAPI.IsCurrentSceneMainMenu();

    bool IModpacksActions.IsLoaded(Modpack modpack)
    {
        return manager.IsLoaded(modpack.Slug);
    }

    List<ModChoice> IModpacksActions.ChoicesFor(Modpack modpack)
    {
        return ChoicesFor(modpack?.Mods ?? new List<ModEntry>());
    }

    Task IModpacksActions.Load(Modpack modpack)
    {
        return manager.Load(modpack);
    }

    Task IModpacksActions.Unload(Modpack modpack)
    {
        return manager.Unload(modpack);
    }

    Task IModpacksActions.Duplicate(Modpack modpack)
    {
        return manager.Duplicate(modpack);
    }

    async Task IModpacksActions.Delete(Modpack modpack)
    {
        var message = "The modpack file is deleted. The mods in it stay installed.";
        if (manager.Settings.HasOwn(modpack))
            message += " Your mods still use the settings of this modpack. To get your own back, press \"Undo settings\" first.";
        if (await Dialogs.Ask("Delete " + modpack.Name + "?", message, null, "Delete", "Cancel") == 0)
            await manager.Delete(modpack);
    }

    bool IModpacksActions.HasOwnSettings(Modpack modpack)
    {
        return manager.Settings.HasOwn(modpack);
    }

    Task IModpacksActions.UseSettings(Modpack modpack)
    {
        return manager.UseSettings(modpack);
    }

    Task IModpacksActions.UndoSettings(Modpack modpack)
    {
        return manager.UndoSettings(modpack);
    }

    void IModpacksActions.ShowFile(Modpack modpack)
    {
        Process.Start("explorer.exe", "/select,\"" + modpack.FilePath + "\"");
    }

    async Task<bool> IModpacksActions.Save(Modpack modpack, Modpack original)
    {
        if (!await manager.Settings.Collect(modpack, original))
            return false;
        var problems = await FindSharingProblems(modpack);
        if (problems.Count > 0 && await Dialogs.Ask("Not for everyone", modpack.Sharing == Sharing.Download
                ? "Your friends can't download these mods from RaftModding. Choose \"Include mods in the file\" to share them:"
                : "These mods aren't installed, so they can't be put into the file:", problems, "Save anyway", "Keep editing") != 0)
            return false;
        return await manager.Save(modpack, original);
    }

    /// <summary>The mods of a modpack that friends wouldn't get.</summary>
    async Task<List<string>> FindSharingProblems(Modpack modpack)
    {
        if (modpack.Sharing == Sharing.Included)
        {
            return modpack.Mods.Where(m => m.File == null && ModLibrary.Find(m.Slug) == null).Select(m => m.DisplayName).ToList();
        }

        var problems = new List<string>();
        var progress = Dialogs.ShowProgress("Checking RaftModding");
        try
        {
            for (var i = 0; i < modpack.Mods.Count && !progress.Cancelled.IsCancellationRequested; i++)
            {
                var mod = modpack.Mods[i];
                progress.Report("Looking for " + mod.DisplayName, (float)i / modpack.Mods.Count);
                if (await RaftModding.Find(mod.Slug) == null)
                    problems.Add(mod.DisplayName);
            }
        }
        catch (WebException e)
        {
            // Saving also has to work offline.
            Warn("Couldn't check the mods on RaftModding: " + e.Message);
        }
        finally
        {
            progress.Close();
        }

        return problems;
    }

    Task<List<PublicModpack>> IModpacksActions.GetPublicModpacks()
    {
        return PublicModpacks.List();
    }

    async Task IModpacksActions.InstallPublic(PublicModpack modpack)
    {
        var installed = await manager.InstallPublic(modpack);
        if (installed == null)
            return;
        var message = installed.IsDamaged ? "The file is damaged, but its mods can still be downloaded." : "It's in your modpacks now.";
        if (await Dialogs.Ask(installed.Name + " is ready", message, null, "Load it now", "Close") == 0)
            await manager.Load(installed);
    }

    void IModpacksActions.OpenPublicFolder()
    {
        Application.OpenURL(PublicModpacks.FolderUrl);
    }
}
