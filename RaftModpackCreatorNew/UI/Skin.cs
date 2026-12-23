using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace ModpacksMod
{
    /// <summary>The font and textures of the game, applied to elements that have a tex-* class.</summary>
    public static class Skin
    {
        static readonly Dictionary<string, Background> Textures = new Dictionary<string, Background>();
        static Font font;

        public static void SetFont(Font value)
        {
            font = value;
        }

        public static void SetTexture(string className, Background texture)
        {
            Textures[className] = texture;
        }

        /// <summary>Has to be called for every element that is created or loaded.</summary>
        public static T Apply<T>(T root) where T : VisualElement
        {
            if (font != null)
                root.style.unityFontDefinition = FontDefinition.FromFont(font);
            root.Query().ForEach(Style);
            return root;
        }

        static void Style(VisualElement element)
        {
            // Raft's menus are controlled with the mouse. Only text fields need the keyboard.
            if (!(element is TextField) && element.GetFirstAncestorOfType<TextField>() == null)
                element.focusable = false;

            foreach (var className in element.GetClasses())
            {
                if (!className.StartsWith("tex-"))
                    continue;
                if (Textures.TryGetValue(className, out var texture))
                {
                    element.style.backgroundImage = new StyleBackground(texture);
                    element.style.unityBackgroundScaleMode = className == "tex-grunge" ? ScaleMode.ScaleAndCrop : ScaleMode.StretchToFill;
                }
                else if (className == "tex-button" || className == "tex-close" || className == "tex-check")
                    element.AddToClassList("no-texture");
            }
        }
    }
}
