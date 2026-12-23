using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Background = UnityEngine.UIElements.Background;

namespace ModpacksMod
{
    /// <summary>Borrows the font and textures of Raft and the loader, so nothing of them has to be shipped with this mod.</summary>
    public static class GameSkin
    {
        const string FontName = "ChineseRocks";

        static readonly Dictionary<string, string> Textures = new Dictionary<string, string>
        {
            { "tex-grunge", "DarkbrownGrunge" },
            { "tex-button", "BigButtonNormal_HD" },
            { "tex-divider", "Divider_Upscaled" },
            { "tex-close", "ExitButtonNormal_Upscaled" },
            { "tex-box", "CheckboxBG" },
            { "tex-check", "CheckboxFill" }
        };

        public static void Load()
        {
            var sprites = Resources.FindObjectsOfTypeAll<Sprite>();
            foreach (var texture in Textures)
            {
                var sprite = sprites.FirstOrDefault(s => s.name == texture.Value);
                if (sprite != null)
                    Skin.SetTexture(texture.Key, Background.FromSprite(sprite));
                else
                    Debug.LogWarning("[Modpacks] There is no texture named " + texture.Value + " anymore.");
            }

            var font = Resources.FindObjectsOfTypeAll<Font>().FirstOrDefault(f => f.name.Replace(" ", "").StartsWith(FontName));
            if (font != null)
                Skin.SetFont(font);
            else
                Debug.LogWarning("[Modpacks] There is no font named " + FontName + " anymore.");
        }
    }
}
