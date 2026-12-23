using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine.UIElements;

namespace ModpacksMod
{
    /// <summary>What the modpacks page can do. Kept apart from the loader, so the page also runs in the ModpacksUI project.</summary>
    public interface IModpacksActions
    {
        List<Modpack> Modpacks { get; }
        string PlayerName { get; }
        bool CanLoad { get; }
        bool IsLoaded(Modpack modpack);

        /// <summary>All mods that can be put into the modpack, with the ones it has ticked.</summary>
        List<ModChoice> ChoicesFor(Modpack modpack);

        Task Load(Modpack modpack);
        Task Unload(Modpack modpack);
        Task Duplicate(Modpack modpack);
        Task Delete(Modpack modpack);
        void ShowFile(Modpack modpack);

        /// <summary>True if the player uses settings from this modpack and their own ones are kept.</summary>
        bool HasOwnSettings(Modpack modpack);

        Task UseSettings(Modpack modpack);
        Task UndoSettings(Modpack modpack);

        /// <returns>False if the player wants to keep editing.</returns>
        Task<bool> Save(Modpack modpack, Modpack original);

        Task<List<PublicModpack>> GetPublicModpacks();
        Task InstallPublic(PublicModpack modpack);
        void OpenPublicFolder();
    }

    public class ModpacksView
    {
        readonly IModpacksActions actions;
        readonly VisualElement root;
        readonly ScrollView list;
        readonly Label details;
        readonly ModPicker picker;

        bool showsPublic;
        string selectedSlug;
        List<PublicModpack> publicModpacks;
        PublicModpack selectedPublic;
        string publicMessage;

        Modpack original;
        Sharing sharing;
        bool sharesSettings;

        public ModpacksView(VisualElement root, IModpacksActions actions)
        {
            this.root = root;
            this.actions = actions;
            list = root.Get<ScrollView>("list");
            details = root.Get<Label>("details");
            details.enableRichText = false;
            picker = new ModPicker(root.Get<ScrollView>("mods"), root.Get<TextField>("search"), root.Get<Label>("count"));

            root.Get<Label>("tab-mine").OnClick(() => ShowTab(false));
            root.Get<Label>("tab-public").OnClick(() => ShowTab(true));

            OnClick("new", () => Edit(null));
            OnClick("edit", () => Edit(Selected));
            OnClick("delete", () => actions.Delete(Selected));
            OnClick("duplicate", () => actions.Duplicate(Selected));
            OnClick("show-file", () => actions.ShowFile(Selected));
            OnClick("settings", () => actions.HasOwnSettings(Selected) ? actions.UndoSettings(Selected) : actions.UseSettings(Selected));
            OnClick("load", () => actions.IsLoaded(Selected) ? actions.Unload(Selected) : actions.Load(Selected));

            OnClick("open-folder", actions.OpenPublicFolder);
            OnClick("refresh", LoadPublic);
            OnClick("install", async () =>
            {
                await actions.InstallPublic(selectedPublic);
                Refresh();
            });

            root.Get<VisualElement>("download").OnClick(() => SetSharing(Sharing.Download));
            root.Get<VisualElement>("included").OnClick(() => SetSharing(Sharing.Included));
            root.Get<VisualElement>("include-settings").OnClick(() => SetSharesSettings(!sharesSettings));
            OnClick("cancel", () => ShowEditor(false));
            OnClick("save", Save);
            root.Get<TextField>("name").RegisterValueChangedCallback(e => UpdateSaveButton());

            ShowEditor(false);
            ShowTab(false);
        }

        Modpack Selected => actions.Modpacks.Find(m => m.Slug == selectedSlug);

        void OnClick(string button, Action action)
        {
            root.Get<Label>(button).OnClick(action);
        }

        void OnClick(string button, Func<Task> action)
        {
            root.Get<Label>(button).OnClick(async () =>
            {
                try
                {
                    await action();
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogException(e);
                }
            });
        }

        public void ShowTab(bool isPublic)
        {
            showsPublic = isPublic;
            root.Get<Label>("tab-mine").EnableInClassList("tab--selected", !isPublic);
            root.Get<Label>("tab-public").EnableInClassList("tab--selected", isPublic);
            root.Get<VisualElement>("footer-mine").Show(!isPublic);
            root.Get<VisualElement>("footer-public").Show(isPublic);
            root.Get<Label>("column-1").text = isPublic ? "" : "Mods";
            root.Get<Label>("column-2").text = isPublic ? "" : "Version";
            root.Get<Label>("column-3").text = isPublic ? "Changed" : "Status";
            if (isPublic && publicModpacks == null)
                LoadPublic();
            else
                Refresh();
        }

        public void Refresh()
        {
            list.Clear();
            if (showsPublic)
                FillPublic();
            else
                FillMine();
            Skin.Apply(list.contentContainer);
        }

        void FillMine()
        {
            var modpacks = actions.Modpacks;
            if (modpacks.All(m => m.Slug != selectedSlug))
                selectedSlug = modpacks.FirstOrDefault()?.Slug;
            foreach (var modpack in modpacks)
            {
                AddRow(modpack.Slug == selectedSlug, () => selectedSlug = modpack.Slug, modpack.Name,
                    modpack.Mods.Count.ToString(), modpack.Version, actions.IsLoaded(modpack) ? "Loaded" : "Not loaded");
            }

            if (modpacks.Count == 0)
                list.Add(Elements.Text("You don't have any modpacks yet.\nPress New to make one, or look at the public modpacks.", "empty"));

            var selected = Selected;
            foreach (var button in new[] { "delete", "duplicate", "show-file", "edit" })
                root.Get<Label>(button).SetEnabled(selected != null);
            var isLoaded = selected != null && actions.IsLoaded(selected);
            var load = root.Get<Label>("load");
            load.SetEnabled(selected != null && actions.CanLoad);
            load.text = isLoaded ? "Unload" : "Load";
            load.EnableInClassList("button--load", !isLoaded);
            load.EnableInClassList("button--unload", isLoaded);
            UpdateSettingsButton(selected, isLoaded);
            details.text = selected == null ? "" : Describe(selected);
        }

        void UpdateSettingsButton(Modpack modpack, bool isLoaded)
        {
            var hasOwn = modpack != null && actions.HasOwnSettings(modpack);
            var button = root.Get<Label>("settings");
            button.Show(hasOwn || modpack != null && modpack.SharesSettings);
            button.text = hasOwn ? "Undo settings" : "Use settings";
            button.SetEnabled(actions.CanLoad && (hasOwn || isLoaded));
        }

        string Describe(Modpack modpack)
        {
            if (!actions.CanLoad)
                return "Go back to the main menu to load or unload modpacks.";
            var text = modpack.IsDamaged ? "This file is damaged, but its mods can still be downloaded. "
                : modpack.IsLegacy ? "Made with Modpacks 1.3. Edit and save it to update it. "
                : string.IsNullOrWhiteSpace(modpack.Description) ? "" : modpack.Description.Trim() + "  ";
            return text + "By " + (modpack.Author.Length > 0 ? modpack.Author : "unknown") + ". "
                + string.Join(", ", modpack.Mods.Select(m => m.DisplayName));
        }

        void FillPublic()
        {
            foreach (var modpack in publicModpacks ?? new List<PublicModpack>())
                AddRow(modpack == selectedPublic, () => selectedPublic = modpack, modpack.DisplayName, "", "", modpack.Changed);
            if (publicMessage != null)
                list.Add(Elements.Text(publicMessage, "empty"));
            root.Get<Label>("install").SetEnabled(selectedPublic != null);
            details.text = "Public modpacks are picked by FranzFischer78. Installing one adds it to your modpacks. Its mods are installed when you load it.";
        }

        void AddRow(bool isSelected, Action select, string name, params string[] columns)
        {
            var row = Elements.Row();
            row.EnableInClassList("row--selected", isSelected);
            row.Add(Elements.Text(name, "row__name"));
            foreach (var column in columns)
                row.Add(Elements.Text(column, "row__detail"));
            row.OnClick(() =>
            {
                select();
                Refresh();
            });
            list.Add(row);
        }

        async void LoadPublic()
        {
            publicModpacks = null;
            selectedPublic = null;
            publicMessage = "Loading...";
            Refresh();
            try
            {
                publicModpacks = await actions.GetPublicModpacks();
                selectedPublic = publicModpacks.FirstOrDefault();
                publicMessage = publicModpacks.Count == 0 ? "There are no public modpacks right now." : null;
            }
            catch (Exception e)
            {
                publicMessage = "The public modpacks can't be loaded.\n" + e.Message;
            }

            Refresh();
        }

        void ShowEditor(bool visible)
        {
            root.Get<VisualElement>("browse").Show(!visible);
            root.Get<VisualElement>("editor").Show(visible);
        }

        public void Edit(Modpack modpack)
        {
            original = modpack;
            root.Get<Label>("editor-title").text = modpack == null ? "New modpack" : "Edit modpack";
            root.Get<TextField>("name").value = modpack?.Name ?? "";
            root.Get<TextField>("version").value = modpack?.Version ?? "1.0";
            root.Get<TextField>("author").value = modpack?.Author ?? actions.PlayerName;
            root.Get<TextField>("description").value = modpack?.Description ?? "";
            SetSharing(modpack?.Sharing ?? Sharing.Download);
            SetSharesSettings(modpack != null && modpack.SharesSettings);
            picker.Set(actions.ChoicesFor(modpack), false);
            UpdateSaveButton();
            ShowEditor(true);
        }

        void UpdateSaveButton()
        {
            root.Get<Label>("save").SetEnabled(root.Get<TextField>("name").value.Trim().Length > 0);
        }

        void SetSharing(Sharing value)
        {
            sharing = value;
            root.Get<VisualElement>("download").EnableInClassList("checked", value == Sharing.Download);
            root.Get<VisualElement>("included").EnableInClassList("checked", value == Sharing.Included);
            root.Get<Label>("sharing-hint").text = value == Sharing.Download
                ? "Small file. Your friends get the mods from RaftModding."
                : "Bigger file. Works offline and with mods that aren't on RaftModding.";
        }

        void SetSharesSettings(bool value)
        {
            sharesSettings = value;
            root.Get<VisualElement>("include-settings").EnableInClassList("checked", value);
        }

        async Task Save()
        {
            var modpack = new Modpack
            {
                Slug = original?.Slug,
                Name = root.Get<TextField>("name").value.Trim(),
                Version = root.Get<TextField>("version").value.Trim(),
                Author = root.Get<TextField>("author").value.Trim(),
                Description = root.Get<TextField>("description").value.Trim(),
                Sharing = sharing,
                SharesSettings = sharesSettings,
                Mods = picker.Selected.Select(m => m.Clone()).ToList()
            };
            if (modpack.Version.Length == 0)
                modpack.Version = "1.0";
            if (!await actions.Save(modpack, original))
                return;
            selectedSlug = modpack.Slug;
            ShowEditor(false);
            ShowTab(false);
        }
    }
}
