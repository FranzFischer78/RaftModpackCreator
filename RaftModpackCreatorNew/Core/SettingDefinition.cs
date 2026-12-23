using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ModpacksMod
{
    /// <summary>A setting that a mod declares for Extra Settings API and that can be shared in a modpack.</summary>
    public class SettingDefinition
    {
        const int MaxTextLength = 1000;

        public string Name;
        public string Label;

        /// <summary>"checkbox", "slider", "combobox" or "input".</summary>
        public string Type;

        string mode;
        string defaultText;
        int maxLength;
        List<string> items;

        /// <summary>
        /// Reads the settings from a modinfo.json. Leaves out keybinds, settings that only exist inside a world,
        /// settings the mod doesn't save, passwords and hidden data.
        /// </summary>
        public static List<SettingDefinition> Read(byte[] modInfo)
        {
            var result = new List<SettingDefinition>();
            JArray declared;
            try
            {
                declared = JObject.Parse(Encoding.UTF8.GetString(modInfo).TrimStart('\uFEFF'))["modSettings"] as JArray;
            }
            catch (JsonException)
            {
                return result;
            }

            foreach (var setting in (declared ?? new JArray()).OfType<JObject>())
            {
                var definition = new SettingDefinition
                {
                    Name = Text(setting["name"]),
                    Label = Text(setting["text"]),
                    Type = Text(setting["type"]).ToLowerInvariant(),
                    mode = Text(setting["mode"]).ToLowerInvariant(),
                    defaultText = Text(setting["default"]),
                    items = (setting["values"] as JArray ?? new JArray()).Select(Text).ToList()
                };
                int.TryParse(Text(setting["max"]), out definition.maxLength);

                var access = Text(setting["access"]).ToLowerInvariant();
                var isShareable = definition.Type == "checkbox" || definition.Type == "slider" || definition.Type == "combobox"
                    || definition.Type == "input" && definition.mode != "password" && definition.mode != "pin";
                if (isShareable && definition.Name.Length > 0 && access != "world" && access != "worldcustom"
                    && Text(setting["dontSave"]).ToLowerInvariant() != "true" && result.All(s => s.Name != definition.Name))
                    result.Add(definition);
            }

            return result;
        }

        /// <summary>Modpacks come from other people, so only values the setting could really have are used.</summary>
        public bool IsValid(JToken value)
        {
            switch (Type)
            {
                case "checkbox":
                    return value.Type == JTokenType.Boolean;
                case "slider":
                    var number = value.Type == JTokenType.Float || value.Type == JTokenType.Integer ? (double)value : double.NaN;
                    return !double.IsNaN(number) && !double.IsInfinity(number);
                case "combobox":
                    // Lists that a mod fills while it runs depend on the PC, for example microphones.
                    return value.Type == JTokenType.String && items.Contains((string)value);
                case "input":
                    return value.Type == JTokenType.String && IsValidText((string)value);
                default:
                    return false;
            }
        }

        bool IsValidText(string text)
        {
            if (text.Length > (maxLength > 0 ? maxLength : MaxTextLength))
                return false;
            switch (mode)
            {
                case "integernumber":
                    return text.All(c => char.IsDigit(c) || c == '-');
                case "decimalnumber":
                    return text.All(c => char.IsDigit(c) || "-+.,eE".IndexOf(c) >= 0);
                case "alphanumeric":
                    return text.All(char.IsLetterOrDigit);
                default:
                    return text.All(c => !char.IsControl(c));
            }
        }

        /// <summary>True for text the player typed, which can be private. Numbers, colors and unchanged texts don't count.</summary>
        public bool IsPersonal(JToken value)
        {
            if (Type != "input" || (string)value == defaultText)
                return false;
            var text = (string)value;
            var isColor = mode == "alphanumeric" && text.Length <= 8 && text.All(Uri.IsHexDigit);
            return !isColor && text.Any(c => !char.IsDigit(c) && !char.IsWhiteSpace(c) && "-+.,".IndexOf(c) < 0);
        }

        public static bool AreSame(JToken a, JToken b)
        {
            var isNumber = a.Type == JTokenType.Float || a.Type == JTokenType.Integer;
            if (isNumber && (b.Type == JTokenType.Float || b.Type == JTokenType.Integer))
                return Math.Abs((double)a - (double)b) < 0.0001;
            return JToken.DeepEquals(a, b);
        }

        static string Text(JToken value)
        {
            return value is JValue simple && simple.Value != null ? Convert.ToString(simple.Value, CultureInfo.InvariantCulture) : "";
        }
    }
}
