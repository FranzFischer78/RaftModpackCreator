using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace ModpacksMod
{
    /// <summary>The window where the player picks the mods for a world.</summary>
    public class WorldModsView
    {
        const string CurrentMods = "current";
        const string PickedMods = "picked";
        const string ModpackPrefix = "modpack:";

        readonly VisualElement root;
        readonly ScrollView sources;
        readonly ModPicker picker;
        readonly WorldProfile profile;
        readonly List<Modpack> modpacks;
        readonly List<ModChoice> choices;
        readonly Action<WorldProfile> save;
        string source;

        /// <param name="choices">All installed mods. The ones to start with are ticked.</param>
        /// <param name="save">Gets the new profile. Not called if the player cancels.</param>
        public WorldModsView(VisualElement root, string world, WorldProfile profile, List<Modpack> modpacks, List<ModChoice> choices, Action<WorldProfile> save)
        {
            this.root = root;
            this.profile = profile;
            this.modpacks = modpacks;
            this.choices = choices;
            this.save = save;

            var title = root.Get<Label>("title");
            title.enableRichText = false;
            title.text = "Mods for " + world;
            sources = root.Get<ScrollView>("sources");
            picker = new ModPicker(root.Get<ScrollView>("mods"), root.Get<TextField>("search"), root.Get<Label>("count"));
            root.Get<VisualElement>("close").OnClick(Close);
            root.Get<Label>("cancel").OnClick(Close);
            root.Get<Label>("save").OnClick(Save);

            Skin.Apply(root);
            Select(profile.Modpack != null && modpacks.Any(m => Slugs.Same(m.Slug, profile.Modpack)) ? ModpackPrefix + profile.Modpack
                : profile.Mods != null ? PickedMods : CurrentMods);
        }

        public void Close()
        {
            root.RemoveFromHierarchy();
        }

        void Select(string value)
        {
            // Picking mods starts from whatever was shown before, for example a modpack.
            if (value == PickedMods && source != null && source.StartsWith(ModpackPrefix))
            {
                var modpack = FindModpack(source);
                foreach (var mod in modpack.Mods.Where(m => choices.All(c => !Slugs.Same(c.Mod.Slug, m.Slug))))
                    choices.Add(new ModChoice { Mod = mod, Note = "Not installed" });
                foreach (var choice in choices)
                    choice.Selected = modpack.Contains(choice.Mod.Slug);
            }

            source = value;
            FillSources();

            var isPicking = value == PickedMods;
            root.Get<TextField>("search").Show(isPicking);
            root.Get<Label>("search-label").Show(isPicking);
            root.Get<ScrollView>("mods").Show(value != CurrentMods);
            root.Get<Label>("count").Show(value != CurrentMods);
            if (isPicking)
                picker.Set(choices, false);
            else if (value != CurrentMods)
                picker.Set(FindModpack(value).Mods.Select(m => new ModChoice { Mod = m, Selected = true }), true);

            root.Get<Label>("hint").text = value == CurrentMods
                ? "The world starts with the mods that are running. You get a warning if some from last time are missing."
                : isPicking
                    ? "Only these mods run in this world. Changing mods marked \"always on\" needs a restart of Raft."
                    : "Only the mods of this modpack run in this world, plus mods that are always on. Changes to the modpack count for the world too.";
        }

        Modpack FindModpack(string value)
        {
            return modpacks.Find(m => Slugs.Same(m.Slug, value.Substring(ModpackPrefix.Length)));
        }

        void FillSources()
        {
            sources.Clear();
            AddSource("Current mods", CurrentMods);
            AddSource("Pick mods", PickedMods);
            foreach (var modpack in modpacks)
                AddSource(modpack.Name, ModpackPrefix + modpack.Slug);
            Skin.Apply(sources.contentContainer);
        }

        void AddSource(string text, string value)
        {
            var row = Elements.Row();
            row.EnableInClassList("row--selected", value == source);
            row.Add(Elements.Text(text, "row__name"));
            row.OnClick(() => Select(value));
            sources.Add(row);
        }

        void Save()
        {
            var result = new WorldProfile { LastUsed = profile.LastUsed };
            if (source == PickedMods)
            {
                result.Mods = picker.Selected;
                result.TurnedOff = choices.Where(c => c.Mod.Permanent && !c.Selected).Select(c => c.Mod.Slug).ToList();
            }
            else if (source != CurrentMods)
                result.Modpack = FindModpack(source).Slug;

            Close();
            save(result);
        }
    }
}
