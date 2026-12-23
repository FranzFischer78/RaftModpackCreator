using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UIElements;

namespace ModpacksMod
{
    public class Interface : MonoBehaviour
    {
        // Above the menus of Raft and the loader. Unity's highest value for them is 32767.
        const int SortingOrder = 32766;

        VisualElement page;
        VisualElement windows;
        VisualTreeAsset worldLayout;
        WorldModsView worldWindow;
        VisualElement worldRoot;
        int escapeFrame = -1;

        public ModpacksView Page { get; private set; }

        /// <summary>Stays true for the rest of the frame in which Escape closed a window, so the key does nothing else.</summary>
        public bool IsWindowOpen => Dialogs.IsOpen || worldRoot?.parent != null || escapeFrame == Time.frameCount;

        public static Interface Create(Transform parent, AssetBundle bundle, IModpacksActions actions)
        {
            var settings = bundle.LoadAsset<PanelSettings>("ModpacksPanelSettings");
            return Create(parent, settings, bundle.LoadAsset<VisualTreeAsset>("ModpacksPage"), bundle.LoadAsset<VisualTreeAsset>("WorldMods"),
                bundle.LoadAsset<VisualTreeAsset>("Dialog"), actions);
        }

        public static Interface Create(Transform parent, PanelSettings settings, VisualTreeAsset pageLayout, VisualTreeAsset worldLayout, VisualTreeAsset dialogLayout, IModpacksActions actions)
        {
            // UIDocument needs its settings before it wakes up.
            var owner = new GameObject("ModpacksInterface");
            owner.SetActive(false);
            owner.transform.SetParent(parent, false);
            settings.sortingOrder = SortingOrder;
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            var result = owner.AddComponent<Interface>();
            owner.SetActive(true);

            var root = document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.StretchToParentSize();
            result.worldLayout = worldLayout;

            result.page = pageLayout.Instantiate();
            result.page.AddToClassList("page");
            result.page.Show(false);
            root.Add(result.page);

            result.windows = new VisualElement { pickingMode = PickingMode.Ignore };
            root.Add(result.windows);
            result.windows.StretchToParentSize();
            var dialogs = new VisualElement { pickingMode = PickingMode.Ignore };
            root.Add(dialogs);
            dialogs.StretchToParentSize();

            Skin.Apply(root);
            Dialogs.Initialize(dialogs, dialogLayout);
            result.Page = new ModpacksView(result.page, actions);
            return result;
        }

        // Unity also sends Escape and Enter to the last button the player clicked, which can be behind our window.
        static void DeselectGameButton()
        {
            var events = EventSystem.current;
            var selected = events == null ? null : events.currentSelectedGameObject;
            if (selected != null && selected.GetComponent<PanelEventHandler>() == null)
                events.SetSelectedGameObject(null);
        }

        /// <summary>Moves the page over an area of the screen, given in pixels from the bottom left. Null hides it.</summary>
        public void PlacePage(Rect? area)
        {
            if (area == null || page.panel == null)
            {
                page.Show(false);
                return;
            }

            var pixels = area.Value;
            var topLeft = RuntimePanelUtils.ScreenToPanel(page.panel, new Vector2(pixels.xMin, Screen.height - pixels.yMax));
            var bottomRight = RuntimePanelUtils.ScreenToPanel(page.panel, new Vector2(pixels.xMax, Screen.height - pixels.yMin));
            page.style.left = topLeft.x;
            page.style.top = topLeft.y;
            page.style.width = bottomRight.x - topLeft.x;
            page.style.height = bottomRight.y - topLeft.y;
            page.Show(true);
        }

        public void OpenWorldMods(string world, WorldProfile profile, List<Modpack> modpacks, List<ModChoice> choices, Action<WorldProfile> save)
        {
            worldWindow?.Close();
            worldRoot = worldLayout.Instantiate();
            worldRoot.pickingMode = PickingMode.Ignore;
            worldRoot.StretchToParentSize();
            windows.Add(worldRoot);
            worldWindow = new WorldModsView(worldRoot, world, profile, modpacks, choices, save);
        }

        // Late, so Raft's windows still see that ours is open and ignore the key.
        void LateUpdate()
        {
            if (IsWindowOpen)
                DeselectGameButton();
            if (!Input.GetKeyDown(KeyCode.Escape) || !IsWindowOpen)
                return;
            escapeFrame = Time.frameCount;
            if (Dialogs.IsOpen)
                Dialogs.Escape();
            else
                worldWindow?.Close();
        }
    }
}
