using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace AlwaysDeagleSpecialDraw
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal const string PluginGuid = "com.local.alwaysdeaglespecialdraw";
        internal const string PluginName = "Always Deagle Special Draw";
        internal const string PluginVersion = "0.2.0";

        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> PreserveEmptyChamberMagazineDraw;
        internal static ConfigEntry<bool> DebugLogging;
        internal static ManualLogSource Log;

        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            Enabled = Config.Bind("General", "Enabled", true, "Enable the Desert Eagle special draw animator override.");
            PreserveEmptyChamberMagazineDraw = Config.Bind("General", "PreserveEmptyChamberMagazineDraw", true, "If the real Desert Eagle chamber is empty and the installed magazine has ammo, do not force the special draw so the original chambering draw can play.");
            DebugLogging = Config.Bind("General", "DebugLogging", false, "Log every time the plugin applies the animator override.");

            _harmony = new Harmony(PluginGuid);
            PatchAll();

            Logger.LogInfo(PluginName + " " + PluginVersion + " loaded.");
        }

        private void OnDestroy()
        {
            if (_harmony != null)
            {
                _harmony.UnpatchSelf();
            }
        }

        private void PatchAll()
        {
            PatchPostfix(
                AccessTools.Method(AccessTools.TypeByName("GClass2055"), "Start", new Type[] { typeof(Action) }),
                typeof(Patches).GetMethod("SpawnOperationStartPostfix", BindingFlags.Static | BindingFlags.NonPublic),
                "GClass2055.Start(Action)");

            PatchPostfix(
                AccessTools.Method(AccessTools.TypeByName("FirearmController"), "SyncWithCharacterSkills"),
                typeof(Patches).GetMethod("FirearmControllerPostfix", BindingFlags.Static | BindingFlags.NonPublic),
                "FirearmController.SyncWithCharacterSkills()");

            PatchPostfix(
                AccessTools.Method(AccessTools.TypeByName("FirearmController"), "method_18"),
                typeof(Patches).GetMethod("FirearmControllerPostfix", BindingFlags.Static | BindingFlags.NonPublic),
                "FirearmController.method_18()");
        }

        private void PatchPostfix(MethodBase original, MethodInfo postfix, string name)
        {
            if (original == null)
            {
                Logger.LogError("Patch target not found: " + name);
                return;
            }

            if (postfix == null)
            {
                Logger.LogError("Patch postfix not found for: " + name);
                return;
            }

            _harmony.Patch(original, postfix: new HarmonyMethod(postfix));
            Logger.LogInfo("Patched " + name);
        }
    }

    internal static class Patches
    {
        private static void SpawnOperationStartPostfix(object __instance)
        {
            DeagleAnimatorOverride.ApplyFromSpawnOperation(__instance, "GClass2055.Start");
        }

        private static void FirearmControllerPostfix(object __instance)
        {
            DeagleAnimatorOverride.ApplyFromFirearmController(__instance, "FirearmController");
        }
    }

    internal static class DeagleAnimatorOverride
    {
        private static readonly HashSet<string> DeagleTemplateIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "668fe5a998b5ad715703ddd6",
            "669fa39b48fc9f8db6035a0c",
            "669fa3d876116c89840b1217",
            "669fa3f88abd2662d80eee77",
            "669fa409933e898cce0c2166"
        };

        internal static void ApplyFromSpawnOperation(object spawnOperation, string source)
        {
            if (!IsEnabled() || spawnOperation == null)
            {
                return;
            }

            try
            {
                object player = GetFieldValue(spawnOperation, "Player_0");
                object weapon = GetFieldValue(spawnOperation, "Weapon_0");
                object animator = GetFieldValue(spawnOperation, "FirearmsAnimator_0");

                Apply(player, weapon, animator, source);
            }
            catch (Exception ex)
            {
                DebugLog(source + " failed: " + ex);
            }
        }

        internal static void ApplyFromFirearmController(object firearmController, string source)
        {
            if (!IsEnabled() || firearmController == null)
            {
                return;
            }

            try
            {
                object player = GetFieldValue(firearmController, "_player");
                object weapon = InvokeMethod(firearmController, "get_Item", Type.EmptyTypes, new object[0]);
                object animator = GetFieldValue(firearmController, "firearmsAnimator_0");

                Apply(player, weapon, animator, source);
            }
            catch (Exception ex)
            {
                DebugLog(source + " failed: " + ex);
            }
        }

        private static void Apply(object player, object weapon, object animator, string source)
        {
            if (player == null || weapon == null || animator == null)
            {
                return;
            }

            if (!IsLocalPlayer(player))
            {
                return;
            }

            if (!IsDeagle(weapon))
            {
                return;
            }

            if (ShouldPreserveChamberingDraw(weapon))
            {
                DebugLog("Skipped Desert Eagle special draw override from " + source + " because the chamber is empty and the installed magazine has ammo.");
                return;
            }

            InvokeMethod(animator, "SetWeaponLevel", new Type[] { typeof(float) }, new object[] { 3f });
            InvokeMethod(animator, "SetAmmoInChamber", new Type[] { typeof(float) }, new object[] { 1f });
            InvokeMethod(animator, "SetAmmoOnMag", new Type[] { typeof(int) }, new object[] { 1 });

            DebugLog("Applied Desert Eagle special draw animator inputs from " + source);
        }

        private static bool IsEnabled()
        {
            return Plugin.Enabled == null || Plugin.Enabled.Value;
        }

        private static bool IsLocalPlayer(object player)
        {
            object value = InvokeMethod(player, "get_IsYourPlayer", Type.EmptyTypes, new object[0]);
            return value is bool && (bool)value;
        }

        private static bool IsDeagle(object weapon)
        {
            object value = InvokeMethod(weapon, "get_TemplateId", Type.EmptyTypes, new object[0]);
            string templateId = value == null ? null : value.ToString();

            return templateId != null && DeagleTemplateIds.Contains(templateId);
        }

        private static bool ShouldPreserveChamberingDraw(object weapon)
        {
            if (Plugin.PreserveEmptyChamberMagazineDraw != null && !Plugin.PreserveEmptyChamberMagazineDraw.Value)
            {
                return false;
            }

            int chamberCount;
            if (!TryInvokeInt(weapon, "get_ChamberAmmoCount", out chamberCount))
            {
                return false;
            }

            if (chamberCount > 0)
            {
                return false;
            }

            int magazineCount;
            if (TryInvokeInt(weapon, "GetCurrentMagazineCount", out magazineCount))
            {
                return magazineCount > 0;
            }

            object magazine = InvokeMethod(weapon, "GetCurrentMagazine", Type.EmptyTypes, new object[0]);
            if (magazine == null)
            {
                return false;
            }

            if (TryInvokeInt(magazine, "get_Count", out magazineCount))
            {
                return magazineCount > 0;
            }

            return true;
        }

        private static bool TryInvokeInt(object instance, string methodName, out int value)
        {
            value = 0;

            object result = InvokeMethod(instance, methodName, Type.EmptyTypes, new object[0]);
            if (result == null)
            {
                return false;
            }

            try
            {
                value = Convert.ToInt32(result);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static object GetFieldValue(object instance, string fieldName)
        {
            if (instance == null)
            {
                return null;
            }

            FieldInfo field = FindField(instance.GetType(), fieldName);
            if (field == null)
            {
                return null;
            }

            return field.GetValue(instance);
        }

        private static FieldInfo FindField(Type type, string fieldName)
        {
            while (type != null)
            {
                FieldInfo field = type.GetField(fieldName, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null)
                {
                    return field;
                }

                type = type.BaseType;
            }

            return null;
        }

        private static object InvokeMethod(object instance, string methodName, Type[] parameterTypes, object[] args)
        {
            if (instance == null)
            {
                return null;
            }

            MethodInfo method = FindMethod(instance.GetType(), methodName, parameterTypes);
            if (method == null)
            {
                return null;
            }

            return method.Invoke(instance, args);
        }

        private static MethodInfo FindMethod(Type type, string methodName, Type[] parameterTypes)
        {
            while (type != null)
            {
                MethodInfo method = type.GetMethod(methodName, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, parameterTypes, null);
                if (method != null)
                {
                    return method;
                }

                type = type.BaseType;
            }

            return null;
        }

        private static void DebugLog(string message)
        {
            if (Plugin.DebugLogging != null && Plugin.DebugLogging.Value && Plugin.Log != null)
            {
                Plugin.Log.LogInfo(message);
            }
        }
    }
}
