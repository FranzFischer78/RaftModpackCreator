using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RaftModLoader;
using UnityEngine;

namespace ModpacksMod
{
    /// <summary>Offers to get the mods when a server refuses the player because some are missing.</summary>
    public class ServerJoin
    {
        readonly ModpackManager modpacks;

        /// <summary>Repeats the last attempt to join.</summary>
        public Action Rejoin;

        /// <summary>The address used in the loader's server list. Joining through it ends in Raft's own join methods.</summary>
        public string ServerListCode;

        public ServerJoin(ModpackManager modpacks)
        {
            this.modpacks = modpacks;
        }

        public async void OnRefused(List<RaftModLoader.Mods> required)
        {
            try
            {
                await Offer(required);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        async Task Offer(List<RaftModLoader.Mods> required)
        {
            while (!RAPI.IsCurrentSceneMainMenu() || LoadSceneManager.IsLoadingScene || ComponentManager<Raft_Network>.Value.IsConnectedToHost)
                await Task.Yield();

            var mods = required.Where(m => Slugs.IsValid(m.modSlug))
                .Select(m => new ModEntry { Slug = m.modSlug, Name = m.modName, Version = m.modVersion }).ToList();
            var needs = modpacks.Installer.FindNeeds(mods, true);
            var lines = mods.Select(m =>
            {
                var need = needs.Find(n => n.Mod == m);
                return need != null ? need.ToString() : m.DisplayName + " " + m.Version + "  (installed, not loaded)";
            }).ToList();

            var answer = await Dialogs.Ask("This server needs more mods",
                needs.Count == 0
                    ? "Load these mods to join:"
                    : "Install and load these mods to join. Mods are programs, so only do this for servers you trust.",
                lines, needs.Count == 0 ? "Load" : "Install and load", "Cancel");
            if (answer != 0 || !await modpacks.LoadMods(mods, true, false))
                return;

            var rejoin = Rejoin;
            if (rejoin == null)
                await Dialogs.Ask("Ready to join", "You have all the mods this server needs.", null, "OK");
            else if (await Dialogs.Ask("Ready to join", "You have all the mods this server needs.", null, "Join again", "Close") == 0)
                rejoin();
        }
    }
}
