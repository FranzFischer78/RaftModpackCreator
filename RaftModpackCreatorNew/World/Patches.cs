using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using RaftModLoader;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;

namespace ModpacksMod
{
    [HarmonyPatch(typeof(LoadGameBox))]
    static class LoadGameBoxPatches
    {
        static string WorldOf(LoadGameBox box)
        {
            return box.selectedGame == null || box.selectedGame.directoryInfo == null ? null : box.selectedGame.directoryInfo.Name;
        }

        static void UpdateText(LoadGameBox box)
        {
            WorldButtons.SetText(box, Modpacks.World.Describe(Modpacks.World.ProfileOf(WorldOf(box))));
        }

        [HarmonyPatch("Open"), HarmonyPostfix]
        static void Open(LoadGameBox __instance, Button ___versionControlButton)
        {
            WorldButtons.Add(__instance.transform, ___versionControlButton, new Vector2(618.3f, 135.6f), () =>
            {
                var world = WorldOf(__instance);
                if (world == null)
                    return;
                Modpacks.OpenWorldMods(world, Modpacks.World.ProfileOf(world), profile =>
                {
                    Modpacks.World.SetProfile(world, profile);
                    UpdateText(__instance);
                });
            });
            UpdateText(__instance);
        }

        [HarmonyPatch("Button_SelectLoad"), HarmonyPostfix]
        static void Select(LoadGameBox __instance)
        {
            UpdateText(__instance);
        }

        [HarmonyPatch("Button_LoadGame"), HarmonyPrefix]
        static bool Load(LoadGameBox __instance)
        {
            var world = WorldOf(__instance);
            return world == null || SaveAndLoad.WorldToLoad == null
                || Modpacks.World.OnStart(world, Modpacks.World.ProfileOf(world), __instance.Button_LoadGame);
        }

        [HarmonyPatch("DeleteSave"), HarmonyPrefix]
        static void BeforeDelete(LoadGameBox __instance, out string __state)
        {
            __state = WorldOf(__instance);
        }

        [HarmonyPatch("DeleteSave"), HarmonyPostfix]
        static void AfterDelete(string __state)
        {
            if (__state != null && !Directory.Exists(Path.Combine(SaveAndLoad.WorldPath, __state)))
                Modpacks.World.Forget(__state);
        }
    }

    [HarmonyPatch(typeof(NewGameBox))]
    static class NewGameBoxPatches
    {
        [HarmonyPatch("Open"), HarmonyPostfix]
        static void Open(NewGameBox __instance)
        {
            Modpacks.World.NewWorld = new WorldProfile();
            var loadGameBox = Resources.FindObjectsOfTypeAll<LoadGameBox>().FirstOrDefault(b => b.gameObject.scene.IsValid());
            var template = loadGameBox == null ? null : Traverse.Create(loadGameBox).Field("versionControlButton").GetValue<Button>();
            // The frame of this window starts 39 above the bottom of its rect.
            WorldButtons.Add(__instance.transform, template, new Vector2(480.9f, 72), () =>
                Modpacks.OpenWorldMods("the new world", Modpacks.World.NewWorld, profile =>
                {
                    Modpacks.World.NewWorld = profile;
                    WorldButtons.SetText(__instance, Modpacks.World.Describe(profile));
                }));
            WorldButtons.SetText(__instance, Modpacks.World.Describe(Modpacks.World.NewWorld));
        }

        [HarmonyPatch("Button_CreateNewGame"), HarmonyPrefix]
        static bool Create(NewGameBox __instance, InputField ___inputfield_GameName)
        {
            var world = SaveAndLoad.SanitizeFileName(___inputfield_GameName.text.TrimEnd());
            return string.IsNullOrEmpty(world) || Modpacks.World.OnStart(world, Modpacks.World.NewWorld, __instance.Button_CreateNewGame);
        }
    }

    /// <summary>Escape closes our window first, not the Raft window behind it.</summary>
    [HarmonyPatch(typeof(MenuBox), "Update")]
    static class MenuBoxPatch
    {
        static bool Prefix()
        {
            return !Modpacks.IsWindowOpen;
        }
    }

    /// <summary>The same for the loader's menu.</summary>
    [HarmonyPatch(typeof(MainMenu), "LateUpdate")]
    static class LoaderMenuPatch
    {
        static bool Prefix()
        {
            return !Input.GetKeyDown(KeyCode.Escape) || !Modpacks.IsWindowOpen;
        }
    }

    [HarmonyPatch(typeof(NetworkModManager), "DisplayMissingMods")]
    static class MissingModsPatch
    {
        // The loader empties the list after showing it.
        static void Prefix(out List<RaftModLoader.Mods> __state)
        {
            __state = NetworkModManager.missingMods.ToList();
        }

        static void Postfix(List<RaftModLoader.Mods> __state)
        {
            NetworkModManager.missingModsMenu.SetActive(false);
            Modpacks.Server.OnRefused(__state);
        }
    }

    // The join patches below remember how the player joined, so ServerJoin can repeat it once the mods are there.

    [HarmonyPatch(typeof(ServersPage), "ConnectToServer")]
    static class ServerListPatch
    {
        static void Prefix(string code, string password, bool showUI, string name)
        {
            Modpacks.Server.ServerListCode = code;
            Modpacks.Server.Rejoin = () => ServersPage.ConnectToServer(code, password, showUI, name);
        }
    }

    [HarmonyPatch(typeof(Raft_Network), "OnJoinWorldThroughCrossPlay")]
    static class JoinByCodePatch
    {
        static void Prefix(Raft_Network __instance, string _worldCode, string _password)
        {
            var listCode = Modpacks.Server.ServerListCode;
            Modpacks.Server.ServerListCode = null;
            if (listCode == null || !Slugs.Same(listCode.Replace("C:", ""), _worldCode))
                Modpacks.Server.Rejoin = () => ComponentManager<Raft_Network>.Value.OnJoinWorldThroughCrossPlay(_worldCode, _password);
        }
    }

    [HarmonyPatch(typeof(Raft_Network), "TryToJoinGame", typeof(CSteamID), typeof(string))]
    static class JoinFriendPatch
    {
        // Dedicated servers all use this account. They can only be joined through the server list.
        const uint DedicatedServer = 1;

        static void Prefix(CSteamID hostId, string password)
        {
            Modpacks.Server.ServerListCode = null;
            if (hostId.GetAccountID().m_AccountID != DedicatedServer)
                Modpacks.Server.Rejoin = () => ComponentManager<Raft_Network>.Value.TryToJoinGame(hostId, password);
        }
    }
}
