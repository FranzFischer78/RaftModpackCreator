using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using HMLLibrary;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ModpacksMod
{
    /// <summary>Puts the settings of mods into modpacks, and asks the player before a modpack changes theirs.</summary>
    public class SharedSettings
    {
        const int MaxValueLength = 200;

        readonly SavedState state;

        public SharedSettings(SavedState state)
        {
            this.state = state;
        }

        /// <summary>Fills in the current settings of the mods, if the modpack shares them.</summary>
        /// <param name="original">The modpack before the changes, or null if it is new.</param>
        /// <returns>False if the player wants to keep editing.</returns>
        public async Task<bool> Collect(Modpack modpack, Modpack original)
        {
            foreach (var mod in modpack.Mods)
                mod.Settings = null;
            if (!modpack.SharesSettings)
                return true;
            if (!RAPI.IsCurrentSceneMainMenu())
            {
                await Dialogs.Ask("Not during a game", "Go back to the main menu to save a modpack with settings.", null, "OK");
                return false;
            }

            var missing = new List<string>();
            var personal = new List<KeyValuePair<ModEntry, SettingDefinition>>();
            foreach (var mod in modpack.Mods)
            {
                var values = ModSettings.Read(mod.Slug);
                if (values == null)
                {
                    mod.Settings = original?.Mods.Find(m => Slugs.Same(m.Slug, mod.Slug))?.Settings;
                    if (mod.Settings == null && ModSettings.DefinitionsOf(mod.Slug).Count > 0)
                        missing.Add(mod.DisplayName);
                }
                else if (values.Count > 0)
                {
                    mod.Settings = new JObject(values.Select(v => new JProperty(v.Key.Name, v.Value)));
                    personal.AddRange(values.Where(v => v.Key.IsPersonal(v.Value)).Select(v => new KeyValuePair<ModEntry, SettingDefinition>(mod, v.Key)));
                }
            }

            if (missing.Count > 0 && await Dialogs.Ask("Some settings are missing",
                    "These mods can only share their settings while they and Extra Settings API are loaded:", missing, "Save anyway", "Keep editing") != 0)
                return false;

            if (modpack.Mods.All(m => m.Settings == null))
            {
                return missing.Count > 0 || await Dialogs.Ask("No settings to share",
                    "None of these mods has settings that can be shared. That only works for mods that use Extra Settings API.", null, "Save anyway", "Keep editing") == 0;
            }

            if (personal.Count > 0)
            {
                var answer = await Dialogs.Ask("Share these texts too?", "They are in the settings of your mods. Everyone who gets the modpack can read them:",
                    personal.Select(p => p.Key.DisplayName + ", " + LabelOf(p.Value) + ": " + Shorten((string)p.Key.Settings[p.Value.Name])).ToList(),
                    "Share them", "Leave them out", "Keep editing");
                if (answer == 2)
                    return false;
                if (answer == 1)
                {
                    foreach (var text in personal)
                        text.Key.Settings.Remove(text.Value.Name);
                }
            }

            if (!modpack.Contains(ModSettings.ApiSlug))
            {
                var answer = await Dialogs.Ask("Add Extra Settings API?", "The settings only work for friends who have this mod, and it isn't in the modpack.", null,
                    "Add it", "Save without it", "Keep editing");
                if (answer == 2)
                    return false;
                if (answer == 0)
                {
                    var api = ModLibrary.Find(ModSettings.ApiSlug);
                    modpack.Mods.Insert(0, api == null ? new ModEntry { Slug = ModSettings.ApiSlug, Name = "Extra Settings API" } : ModLibrary.ToEntry(api));
                }
            }

            return true;
        }

        /// <summary>The player saved their own settings into this modpack, so there is nothing to ask when they load it.</summary>
        public void OnSaved(Modpack modpack)
        {
            foreach (var mod in modpack.Mods.Where(m => m.Settings != null && ModSettings.IsReady(m.Slug)))
                state.AnsweredSettings[KeyOf(modpack, mod)] = ChecksumOf(mod);
            state.Save();
        }

        /// <summary>Waits until the settings that <see cref="Offer"/> would ask about can be changed.</summary>
        public Task WhenReady(Modpack modpack)
        {
            return ModSettings.WhenReady(modpack.Mods.Where(m => IsUnanswered(modpack, m)).Select(m => m.Slug));
        }

        /// <summary>Asks once for every version of the settings whether the player wants to use them.</summary>
        public async Task Offer(Modpack modpack)
        {
            var mods = modpack.Mods.Where(m => IsUnanswered(modpack, m) && ModSettings.IsReady(m.Slug)).ToList();
            if (mods.Count == 0)
                return;
            var changes = ModSettings.FindChanges(mods);
            if (changes.Count > 0)
                await AskAndUse(modpack, changes);
            foreach (var mod in mods)
                state.AnsweredSettings[KeyOf(modpack, mod)] = ChecksumOf(mod);
            state.Save();
        }

        /// <summary>For players who said no before, or changed something since.</summary>
        public async Task Use(Modpack modpack)
        {
            await ModSettings.WhenReady(modpack.Mods.Where(m => m.Settings != null).Select(m => m.Slug));
            var changes = ModSettings.FindChanges(modpack.Mods);
            if (changes.Count > 0)
                await AskAndUse(modpack, changes);
            else if (modpack.Mods.Any(m => m.Settings != null && ModSettings.IsReady(m.Slug)))
                await Dialogs.Ask("Nothing to change", "You already use the settings of this modpack.", null, "OK");
            else
                await Dialogs.Ask("That doesn't work right now", "Extra Settings API and the mods have to be loaded.", null, "OK");
        }

        async Task AskAndUse(Modpack modpack, List<SettingChange> changes)
        {
            var answer = await Dialogs.Ask("Use the settings of " + modpack.Name + "?",
                "The modpack changes these settings of your mods. Your own are kept, so you can go back with \"Undo settings\".", Describe(changes), "Use them", "Keep mine");
            if (answer != 0)
                return;
            Remember(modpack, changes);
            ModSettings.Apply(changes);
        }

        void Remember(Modpack modpack, List<SettingChange> changes)
        {
            if (!state.OwnSettings.TryGetValue(modpack.Slug, out var own))
                state.OwnSettings[modpack.Slug] = own = new List<ModEntry>();
            foreach (var change in changes)
            {
                var mod = own.Find(m => Slugs.Same(m.Slug, change.Mod.Slug));
                if (mod == null)
                    own.Add(mod = new ModEntry { Slug = change.Mod.Slug, Name = change.Mod.Name, Settings = new JObject() });
                // An older value is from before the first version of the modpack, so it is the player's own one.
                if (mod.Settings[change.Setting.Name] == null)
                    mod.Settings[change.Setting.Name] = change.Current;
            }

            state.Save();
        }

        public bool HasOwn(Modpack modpack)
        {
            return state.OwnSettings.ContainsKey(modpack.Slug);
        }

        /// <summary>Sets the settings back to what they were before the modpack changed them.</summary>
        public async Task Undo(Modpack modpack)
        {
            if (!state.OwnSettings.TryGetValue(modpack.Slug, out var own))
                return;
            await ModSettings.WhenReady(own.Select(m => m.Slug));
            var ready = own.Where(m => ModSettings.IsReady(m.Slug)).ToList();
            var changes = ModSettings.FindChanges(ready);
            if (changes.Count > 0)
            {
                if (await Dialogs.Ask("Go back to your own settings?", "These settings change back to what they were before you used " + modpack.Name + ":",
                        Describe(changes), "Undo settings", "Cancel") != 0)
                    return;
                ModSettings.Apply(changes);
            }

            own.RemoveAll(ready.Contains);
            if (own.Count == 0)
                state.OwnSettings.Remove(modpack.Slug);
            state.Save();
            if (own.Count > 0)
                await Dialogs.Ask(ready.Count == 0 ? "Load the mods first" : "Not everything yet",
                    "To get your settings for these mods back, load them and Extra Settings API and press \"Undo settings\" again:", own.Select(m => m.DisplayName).ToList(), "OK");
            else if (changes.Count == 0)
                await Dialogs.Ask("Nothing to change", "You already have your own settings.", null, "OK");
        }

        public void Forget(Modpack modpack)
        {
            state.OwnSettings.Remove(modpack.Slug);
            foreach (var key in state.AnsweredSettings.Keys.Where(k => k.StartsWith(modpack.Slug + "/", StringComparison.OrdinalIgnoreCase)).ToList())
                state.AnsweredSettings.Remove(key);
            state.Save();
        }

        bool IsUnanswered(Modpack modpack, ModEntry mod)
        {
            return mod.Settings != null && !(state.AnsweredSettings.TryGetValue(KeyOf(modpack, mod), out var checksum) && checksum == ChecksumOf(mod));
        }

        static string KeyOf(Modpack modpack, ModEntry mod)
        {
            return modpack.Slug + "/" + mod.Slug;
        }

        static string ChecksumOf(ModEntry mod)
        {
            return ModpackFile.Sha256(Encoding.UTF8.GetBytes(mod.Settings.ToString(Formatting.None)));
        }

        static List<string> Describe(IEnumerable<SettingChange> changes)
        {
            return changes.Select(c => c.Mod.DisplayName + ", " + LabelOf(c.Setting) + ": " + ToText(c.Wanted) + "  (now " + ToText(c.Current) + ")").ToList();
        }

        static string LabelOf(SettingDefinition setting)
        {
            // Some mods indent their settings with lines.
            var label = HUtils.StripRichText(setting.Label).Trim(' ', '|', '-', ':');
            return label.Length > 0 ? label : setting.Name;
        }

        static string ToText(JToken value)
        {
            switch (value.Type)
            {
                case JTokenType.Boolean:
                    return (bool)value ? "on" : "off";
                case JTokenType.Float:
                    return ((double)value).ToString("0.###");
                default:
                    var text = value.ToString();
                    return text.Length == 0 ? "empty" : Shorten(text);
            }
        }

        static string Shorten(string text)
        {
            return text.Length > MaxValueLength ? text.Substring(0, MaxValueLength) + "..." : text;
        }
    }
}
