using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace ModpacksMod
{
    /// <summary>Switches to the mods of a world before it is created or loaded.</summary>
    public class WorldStart
    {
        readonly SavedState state;
        readonly ModpackManager modpacks;
        bool isPreparing;
        bool isAllowed;
        string currentWorld;

        /// <summary>What the player picked in the New Game window.</summary>
        public WorldProfile NewWorld = new WorldProfile();

        public WorldStart(SavedState state, ModpackManager modpacks)
        {
            this.state = state;
            this.modpacks = modpacks;
        }

        public WorldProfile ProfileOf(string world)
        {
            return world != null && state.Worlds.TryGetValue(world, out var profile) ? profile : new WorldProfile();
        }

        public void SetProfile(string world, WorldProfile profile)
        {
            state.Worlds[world] = profile;
            state.Save();
        }

        public void Forget(string world)
        {
            if (state.Worlds.Remove(world))
                state.Save();
        }

        /// <summary>A short text for the button, like "Mods: My modpack".</summary>
        public string Describe(WorldProfile profile)
        {
            if (profile.Modpack != null)
                return "Mods: " + (modpacks.Find(profile.Modpack)?.Name ?? "not found");
            return profile.Mods == null ? "Select mods" : "Mods: " + profile.Mods.Count + " selected";
        }

        /// <summary>Called when the player starts a world.</summary>
        /// <param name="start">Starts the world again once the mods are ready.</param>
        /// <returns>True if the world can start right now.</returns>
        public bool OnStart(string world, WorldProfile profile, Action start)
        {
            if (isPreparing)
                return false;
            if (isAllowed || !profile.HasChoice && MissingFromLastTime(profile).Count == 0)
            {
                currentWorld = world;
                state.Worlds[world] = profile;
                RememberMods();
                return true;
            }

            PrepareAndStart(profile, start);
            return false;
        }

        /// <summary>Remembers which mods run, so the player can be warned if some are missing next time.</summary>
        public void RememberMods()
        {
            if (currentWorld == null)
                return;
            ProfileOf(currentWorld).LastUsed = ModLibrary.Running.Select(ModLibrary.ToEntry).ToList();
            state.Save();
        }

        public void OnLeave()
        {
            currentWorld = null;
        }

        async void PrepareAndStart(WorldProfile profile, Action start)
        {
            isPreparing = true;
            var isReady = false;
            try
            {
                isReady = await Prepare(profile);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                isPreparing = false;
            }

            if (!isReady || !RAPI.IsCurrentSceneMainMenu())
                return;
            isAllowed = true;
            try
            {
                start();
            }
            finally
            {
                isAllowed = false;
            }
        }

        async Task<bool> Prepare(WorldProfile profile)
        {
            if (profile.Modpack != null)
            {
                var modpack = modpacks.Find(profile.Modpack);
                if (modpack != null)
                    return await modpacks.SwitchTo(modpack.Mods, new string[0], modpack);
                return await Dialogs.Ask("Modpack not found", "The modpack of this world isn't installed anymore.", null,
                    "Use the current mods", "Cancel") == 0;
            }

            if (profile.Mods != null)
                return await modpacks.SwitchTo(profile.Mods, profile.TurnedOff, null);

            var missing = MissingFromLastTime(profile);
            var answer = await Dialogs.Ask("Not the same mods as last time",
                "This world was last played with these mods, and they aren't running now. Items and buildings from them can get lost.",
                missing.Select(m => m.DisplayName).ToList(), "Load them", "Play without", "Cancel");
            if (answer == 0)
                return await modpacks.LoadMods(missing, false, true);
            return answer == 1;
        }

        static List<ModEntry> MissingFromLastTime(WorldProfile profile)
        {
            return profile.LastUsed.Where(m =>
            {
                var mod = ModLibrary.Find(m.Slug);
                return mod == null || !ModLibrary.IsRunning(mod);
            }).ToList();
        }
    }
}
