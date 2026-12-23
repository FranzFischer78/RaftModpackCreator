using I2.Loc;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ModpacksMod
{
    /// <summary>The Select mods buttons in Raft's New Game and Load Game windows, copied from a button Raft has there.</summary>
    public static class WorldButtons
    {
        const string Name = "Modpacks_SelectMods";
        const int MaxLength = 26;

        /// <param name="template">The World backups button of the Load Game window.</param>
        public static void Add(Transform window, Button template, Vector2 position, UnityAction onClick)
        {
            if (template == null || window.Find(Name) != null)
                return;

            var button = Object.Instantiate(template, window);
            button.name = Name;
            foreach (var localize in button.GetComponentsInChildren<Localize>(true))
                Object.DestroyImmediate(localize);
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(onClick);
            button.interactable = true;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            button.gameObject.SetActive(true);
        }

        public static void SetText(Component window, string text)
        {
            var button = window == null ? null : window.transform.Find(Name);
            var label = button == null ? null : button.GetComponentInChildren<Text>(true);
            if (label == null)
                return;
            // A second line would push the text out of place.
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.supportRichText = false;
            label.text = text.Length > MaxLength ? text.Substring(0, MaxLength - 3).TrimEnd() + "..." : text;
        }

        public static void RemoveAll()
        {
            foreach (var button in Resources.FindObjectsOfTypeAll<Button>())
            {
                if (button.name == Name)
                    Object.Destroy(button.gameObject);
            }
        }
    }
}
