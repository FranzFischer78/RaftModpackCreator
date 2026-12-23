using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace ModpacksMod
{
    public static class Elements
    {
        /// <summary>Finds an element that has to be in the layout.</summary>
        public static T Get<T>(this VisualElement root, string name) where T : VisualElement
        {
            return root.Q<T>(name) ?? throw new InvalidOperationException("The layout has no " + typeof(T).Name + " named " + name + ".");
        }

        public static void OnClick(this VisualElement element, Action action)
        {
            element.AddManipulator(new Clickable(action));
        }

        public static void Show(this VisualElement element, bool visible)
        {
            element.EnableInClassList("hidden", !visible);
        }

        public static Label Text(string text, params string[] classes)
        {
            // Names come from other people's files, so tags like <size> must not have an effect.
            var label = new Label(text) { enableRichText = false };
            label.AddToClassList("text");
            foreach (var name in classes)
                label.AddToClassList(name);
            return label;
        }

        public static VisualElement Row()
        {
            var row = new VisualElement();
            row.AddToClassList("row");
            row.AddToClassList("tex-grunge");
            return row;
        }

        public static VisualElement Checkbox()
        {
            var box = new VisualElement();
            box.AddToClassList("checkbox");
            box.AddToClassList("tex-box");
            var mark = new VisualElement();
            mark.AddToClassList("checkbox__mark");
            mark.AddToClassList("tex-check");
            box.Add(mark);
            return box;
        }
    }

    /// <summary>A mod that can be ticked in a list.</summary>
    public class ModChoice
    {
        public ModEntry Mod;
        public bool Selected;

        /// <summary>For example "Not installed".</summary>
        public string Note;
    }

    /// <summary>The searchable list of mods with checkboxes.</summary>
    public class ModPicker
    {
        readonly ScrollView list;
        readonly TextField search;
        readonly Label count;
        List<ModChoice> choices = new List<ModChoice>();
        bool isReadOnly;

        public ModPicker(ScrollView list, TextField search, Label count)
        {
            this.list = list;
            this.search = search;
            this.count = count;
            search.RegisterValueChangedCallback(e => Rebuild());
        }

        public IEnumerable<ModChoice> Choices => choices;

        public List<ModEntry> Selected => choices.Where(c => c.Selected).Select(c => c.Mod).ToList();

        public void Set(IEnumerable<ModChoice> mods, bool readOnly)
        {
            // Ticked mods first, so opening a modpack shows what is in it.
            choices = mods.OrderByDescending(c => c.Selected).ThenBy(c => c.Mod.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
            isReadOnly = readOnly;
            search.SetValueWithoutNotify("");
            list.scrollOffset = UnityEngine.Vector2.zero;
            Rebuild();
        }

        void Rebuild()
        {
            list.Clear();
            var text = search.value.Trim();
            var visible = choices.Where(c => text.Length == 0 || c.Mod.DisplayName.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
            foreach (var choice in visible)
                list.Add(CreateRow(choice));
            if (visible.Count == 0)
                list.Add(Elements.Text(choices.Count == 0 ? "There are no mods here." : "No mod has this in its name.", "empty"));
            Skin.Apply(list.contentContainer);
            UpdateCount();
        }

        VisualElement CreateRow(ModChoice choice)
        {
            var row = Elements.Row();
            row.EnableInClassList("checked", choice.Selected);
            row.Add(Elements.Checkbox());
            row.Add(Elements.Text(choice.Mod.DisplayName, "row__name"));
            if (choice.Note != null)
                row.Add(Elements.Text(choice.Note, "text--small", "row__note"));
            row.Add(Elements.Text(string.IsNullOrEmpty(choice.Mod.Version) ? "newest" : choice.Mod.Version, "row__detail"));
            if (!isReadOnly)
            {
                row.OnClick(() =>
                {
                    choice.Selected = !choice.Selected;
                    row.EnableInClassList("checked", choice.Selected);
                    UpdateCount();
                });
            }

            return row;
        }

        void UpdateCount()
        {
            var selected = choices.Count(c => c.Selected);
            count.text = selected == 1 ? "1 mod" : selected + " mods";
        }
    }
}
