using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using HarmonyLib;
using HMLLibrary;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ModpacksMod
{
    /// <summary>
    /// Extra Settings API replaces the code in these functions with its own while it runs. Because the mod is a parameter,
    /// they work for the settings of any mod.
    /// </summary>
    public class ExtraSettings
    {
        /// <summary>Returns null while Extra Settings API isn't running or doesn't know the mod yet.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static object ExtraSettingsAPI_GetCallerFromMod(Mod mod) => null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool ExtraSettingsAPI_GetCheckboxState(Mod mod, string name) => false;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static float ExtraSettingsAPI_GetSliderRealValue(Mod mod, string name) => 0;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static string ExtraSettingsAPI_GetComboboxSelectedItem(Mod mod, string name) => null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static string ExtraSettingsAPI_GetInputValue(Mod mod, string name) => null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ExtraSettingsAPI_SetCheckboxState(Mod mod, string name, bool value) { }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ExtraSettingsAPI_SetSliderValue(Mod mod, string name, float value) { }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ExtraSettingsAPI_SetComboboxSelectedItem(Mod mod, string name, string value) { }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ExtraSettingsAPI_SetInputValue(Mod mod, string name, string value) { }
    }

    /// <summary>A setting whose current value isn't the wanted one.</summary>
    public class SettingChange
    {
        public ModEntry Mod;
        public Mod Target;
        public SettingDefinition Setting;
        public JToken Current;
        public JToken Wanted;
    }

    /// <summary>Reads and changes the settings that mods have through Extra Settings API.</summary>
    public static class ModSettings
    {
        public const string ApiSlug = "extra-settings-api";
        const float ReadyTimeout = 5;

        public static List<SettingDefinition> DefinitionsOf(string slug)
        {
            var file = ModLibrary.Find(slug)?.modinfo.modFiles.FirstOrDefault(f => f.Key.EndsWith("modinfo.json", StringComparison.OrdinalIgnoreCase));
            return file?.Value == null ? new List<SettingDefinition>() : SettingDefinition.Read(file.Value.Value);
        }

        /// <summary>Returns null if the settings of this mod can't be used right now.</summary>
        static Mod FindReady(string slug)
        {
            var installed = ModLibrary.Find(slug);
            if (installed == null || !ModLibrary.IsRunning(installed) || !installed.modinfo.mainClass)
                return null;
            var mod = installed.modinfo.mainClass;
            return ExtraSettings.ExtraSettingsAPI_GetCallerFromMod(mod) == null ? null : mod;
        }

        /// <summary>True if the settings of this mod can be read and changed right now.</summary>
        public static bool IsReady(string slug)
        {
            return FindReady(slug) != null;
        }

        /// <summary>Extra Settings API needs a moment to notice mods that were just loaded.</summary>
        public static async Task WhenReady(IEnumerable<string> slugs)
        {
            var api = ModLibrary.Find(ApiSlug);
            if (api == null || !ModLibrary.IsRunning(api))
                return;
            var waiting = slugs.Where(s => DefinitionsOf(s).Count > 0 && ModLibrary.IsRunning(ModLibrary.Find(s))).ToList();
            var start = Time.realtimeSinceStartup;
            while (waiting.Any(s => !IsReady(s)) && Time.realtimeSinceStartup - start < ReadyTimeout)
                await Task.Yield();
        }

        /// <returns>Null if the settings can't be read, because the mod or Extra Settings API isn't running.</returns>
        public static Dictionary<SettingDefinition, JToken> Read(string slug)
        {
            var mod = FindReady(slug);
            if (mod == null)
                return null;
            var values = new Dictionary<SettingDefinition, JToken>();
            foreach (var setting in DefinitionsOf(slug))
            {
                var value = TryGet(mod, setting);
                if (value != null && setting.IsValid(value))
                    values[setting] = value;
            }

            return values;
        }

        /// <summary>Compares the settings in these entries with the ones the mods have now.</summary>
        public static List<SettingChange> FindChanges(IEnumerable<ModEntry> mods)
        {
            var changes = new List<SettingChange>();
            foreach (var mod in mods.Where(m => m.Settings != null))
            {
                var current = Read(mod.Slug);
                if (current == null)
                    continue;
                foreach (var setting in current)
                {
                    var wanted = mod.Settings[setting.Key.Name];
                    if (wanted != null && setting.Key.IsValid(wanted) && !SettingDefinition.AreSame(setting.Value, wanted))
                        changes.Add(new SettingChange { Mod = mod, Target = FindReady(mod.Slug), Setting = setting.Key, Current = setting.Value, Wanted = wanted });
                }
            }

            return changes;
        }

        public static void Apply(IEnumerable<SettingChange> changes)
        {
            foreach (var mod in changes.GroupBy(c => c.Target))
            {
                foreach (var change in mod)
                    TrySet(change);
                NotifyClosed(mod.Key);
            }
        }

        // Some mods only look at their settings when the player closes the settings menu.
        static void NotifyClosed(Mod mod)
        {
            try
            {
                var caller = ExtraSettings.ExtraSettingsAPI_GetCallerFromMod(mod);
                var call = caller == null ? null : AccessTools.Method(caller.GetType(), "Call");
                if (call != null)
                    call.Invoke(caller, new[] { Enum.Parse(call.GetParameters()[0].ParameterType, "Close") });
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Modpacks] " + mod.name + " didn't notice its new settings: " + e.Message);
            }
        }

        static JToken TryGet(Mod mod, SettingDefinition setting)
        {
            try
            {
                return Get(mod, setting);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Modpacks] Couldn't read the setting " + setting.Name + " of " + mod.name + ": " + e.Message);
                return null;
            }
        }

        static void TrySet(SettingChange change)
        {
            try
            {
                Set(change.Target, change.Setting, change.Wanted);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Modpacks] Couldn't change the setting " + change.Setting.Name + " of " + change.Target.name + ": " + e.Message);
            }
        }

        static JToken Get(Mod mod, SettingDefinition setting)
        {
            switch (setting.Type)
            {
                case "checkbox":
                    return ExtraSettings.ExtraSettingsAPI_GetCheckboxState(mod, setting.Name);
                case "slider":
                    return ExtraSettings.ExtraSettingsAPI_GetSliderRealValue(mod, setting.Name);
                case "combobox":
                    return ExtraSettings.ExtraSettingsAPI_GetComboboxSelectedItem(mod, setting.Name) ?? "";
                default:
                    return ExtraSettings.ExtraSettingsAPI_GetInputValue(mod, setting.Name) ?? "";
            }
        }

        static void Set(Mod mod, SettingDefinition setting, JToken value)
        {
            switch (setting.Type)
            {
                case "checkbox":
                    ExtraSettings.ExtraSettingsAPI_SetCheckboxState(mod, setting.Name, (bool)value);
                    break;
                case "slider":
                    ExtraSettings.ExtraSettingsAPI_SetSliderValue(mod, setting.Name, (float)value);
                    break;
                case "combobox":
                    ExtraSettings.ExtraSettingsAPI_SetComboboxSelectedItem(mod, setting.Name, (string)value);
                    break;
                default:
                    ExtraSettings.ExtraSettingsAPI_SetInputValue(mod, setting.Name, (string)value);
                    break;
            }
        }
    }
}
