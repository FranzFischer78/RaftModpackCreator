using System.Linq;
using HMLLibrary;
using RaftModLoader;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ModpacksMod
{
    /// <summary>The Modpacks entry in the loader menu. Its content is drawn by <see cref="Interface"/> on top of this empty page.</summary>
    public class LoaderPage : MenuPage
    {
        const string PageName = "Modpacks";
        const string ButtonPrefix = "RMLMainMenuLButton_";

        readonly Vector3[] corners = new Vector3[4];
        Interface content;
        Canvas menu;
        CanvasGroup group;

        public static LoaderPage Create(Interface content)
        {
            var pageObject = new GameObject(PageName, typeof(RectTransform));
            pageObject.SetActive(false);
            var rect = (RectTransform)pageObject.transform;
            rect.SetParent(MainMenu.pages.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;

            var page = pageObject.AddComponent<LoaderPage>();
            page.content = content;
            page.menu = MainMenu.instance.GetComponent<Canvas>();
            page.group = MainMenu.pages.GetComponent<CanvasGroup>();
            MainMenu.menuPages[PageName] = page;

            var buttons = MainMenu.LeftPagesButtons.transform;
            var template = buttons.Find(ButtonPrefix + "ModManager");
            var button = Instantiate(template.gameObject, buttons);
            button.name = ButtonPrefix + PageName;
            button.transform.SetSiblingIndex(template.GetSiblingIndex() + 1);
            button.GetComponentInChildren<TextMeshProUGUI>(true).text = PageName;
            var icon = HLib.bundle.LoadAsset<Sprite>("icon_modpack");
            var image = button.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i.name == "Icon");
            if (icon != null && image != null)
                image.sprite = icon;
            button.GetComponent<Button>().interactable = true;
            button.GetComponent<Button>().onClick.AddListener(() => MainMenu.ChangeMenu(PageName));
            return page;
        }

        public void Remove()
        {
            if (MainMenu.instance.CurrentPage == PageName)
                MainMenu.ChangeMenu("Home");
            MainMenu.menuPages.Remove(PageName);
            var button = MainMenu.LeftPagesButtons.transform.Find(ButtonPrefix + PageName);
            if (button != null)
                Destroy(button.gameObject);
            Destroy(gameObject);
        }

        public override void OnPageOpen()
        {
            content.Page.Refresh();
        }

        void OnDisable()
        {
            if (content != null)
                content.PlacePage(null);
        }

        // The loader moves and scales its menu while it opens, so follow it.
        void LateUpdate()
        {
            var isVisible = MainMenu.IsOpen && menu.enabled && group.alpha > 0.5f && !RConsole.isOpen;
            if (!isVisible)
            {
                content.PlacePage(null);
                return;
            }

            ((RectTransform)transform).GetWorldCorners(corners);
            var camera = menu.renderMode == RenderMode.ScreenSpaceOverlay ? null : menu.worldCamera;
            var bottomLeft = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            var topRight = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
            content.PlacePage(Rect.MinMaxRect(bottomLeft.x, bottomLeft.y, topRight.x, topRight.y));
        }
    }
}
