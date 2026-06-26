using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace AlwaysDeagleSpecialDraw
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal const string PluginGuid = "com.local.alwaysdeaglespecialdraw";
        internal const string PluginName = "Always Deagle Special Draw";
        internal const string PluginVersion = "0.5.0";

        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> PreserveEmptyChamberMagazineDraw;
        internal static ConfigEntry<float> RestoreWeaponLevelAfterChamberingDelay;
        internal static ConfigEntry<bool> DebugLogging;
        internal static ManualLogSource Log;

        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            Enabled = Config.Bind("General", "Enabled", true, "Enable the Desert Eagle special draw animator override.");
            PreserveEmptyChamberMagazineDraw = Config.Bind("General", "PreserveEmptyChamberMagazineDraw", true, "If the real Desert Eagle chamber is empty and the installed magazine has ammo, do not force the special draw so the original chambering draw can play.");
            RestoreWeaponLevelAfterChamberingDelay = Config.Bind("General", "RestoreWeaponLevelAfterChamberingDelay", 1.25f, "Seconds to keep WeaponLevel suppressed after an empty-chamber draw before restoring WeaponLevel=3 for later reload animations.");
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

        private void Update()
        {
            DeagleAnimatorOverride.ProcessPendingRestores();
        }

        private void PatchAll()
        {
            Type firearmControllerType = AccessTools.TypeByName("FirearmController");

            PatchPrefixAndPostfix(
                AccessTools.Method(AccessTools.TypeByName("GClass2055"), "Start", new Type[] { typeof(Action) }),
                typeof(Patches).GetMethod("SpawnOperationStartPrefix", BindingFlags.Static | BindingFlags.NonPublic),
                typeof(Patches).GetMethod("SpawnOperationStartPostfix", BindingFlags.Static | BindingFlags.NonPublic),
                "GClass2055.Start(Action)");

            PatchPrefixesByName(
                firearmControllerType,
                "CanStartReload",
                typeof(Patches).GetMethod("FirearmControllerReloadPrefix", BindingFlags.Static | BindingFlags.NonPublic),
                "FirearmController.CanStartReload");

            PatchPrefixesByName(
                firearmControllerType,
                "ShouldForceQuickReload",
                typeof(Patches).GetMethod("FirearmControllerReloadPrefix", BindingFlags.Static | BindingFlags.NonPublic),
                "FirearmController.ShouldForceQuickReload");

            PatchPrefixesByName(
                firearmControllerType,
                "ReloadMag",
                typeof(Patches).GetMethod("FirearmControllerReloadPrefix", BindingFlags.Static | BindingFlags.NonPublic),
                "FirearmController.ReloadMag");

            PatchPrefixesByName(
                firearmControllerType,
                "QuickReloadMag",
                typeof(Patches).GetMethod("FirearmControllerReloadPrefix", BindingFlags.Static | BindingFlags.NonPublic),
                "FirearmController.QuickReloadMag");
        }

        private void PatchPrefixAndPostfix(MethodBase original, MethodInfo prefix, MethodInfo postfix, string name)
        {
            if (original == null)
            {
                Logger.LogError("Patch target not found: " + name);
                return;
            }

            if (prefix == null)
            {
                Logger.LogError("Patch prefix not found for: " + name);
                return;
            }

            if (postfix == null)
            {
                Logger.LogError("Patch postfix not found for: " + name);
                return;
            }

            _harmony.Patch(original, prefix: new HarmonyMethod(prefix), postfix: new HarmonyMethod(postfix));
            Logger.LogInfo("Patched " + name);
        }

        private void PatchPrefixesByName(Type type, string methodName, MethodInfo prefix, string name)
        {
            if (type == null)
            {
                Logger.LogError("Patch target type not found for: " + name);
                return;
            }

            if (prefix == null)
            {
                Logger.LogError("Patch prefix not found for: " + name);
                return;
            }

            int count = 0;
            MethodInfo[] methods = type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            for (int i = 0; i < methods.Length; i++)
            {
                if (methods[i].Name == methodName)
                {
                    _harmony.Patch(methods[i], prefix: new HarmonyMethod(prefix));
                    count++;
                }
            }

            if (count == 0)
            {
                Logger.LogError("Patch target not found: " + name);
                return;
            }

            Logger.LogInfo("Patched " + name + " overloads: " + count);
        }
    }

    internal static class Patches
    {
        private static void SpawnOperationStartPrefix(object __instance, out object __state)
        {
            __state = DeagleAnimatorOverride.ApplyFromSpawnOperationPrefix(__instance, "GClass2055.Start Prefix");
        }

        private static void SpawnOperationStartPostfix(object __instance, object __state)
        {
            DeagleAnimatorOverride.ApplyFromSpawnOperationPostfix(__instance, __state, "GClass2055.Start Postfix");
        }

        private static void FirearmControllerReloadPrefix(object __instance, MethodBase __originalMethod)
        {
            string methodName = __originalMethod == null ? "FirearmController reload" : __originalMethod.DeclaringType.Name + "." + __originalMethod.Name;
            DeagleAnimatorOverride.ApplyMasteryFromFirearmController(__instance, methodName + " Prefix");
        }
    }

    internal static class DeagleAnimatorOverride
        {
            private static readonly List<PendingRestore> PendingRestores = new List<PendingRestore>();

            private static readonly HashSet<string> DeagleTemplateIds = new HashSet<string>(StringComparer.Ordinal)
            {
                "668fe5a998b5ad715703ddd6",
            "669fa39b48fc9f8db6035a0c",
            "669fa3d876116c89840b1217",
            "669fa3f88abd2662d80eee77",
            "669fa409933e898cce0c2166"
        };

        internal static object ApplyFromSpawnOperationPrefix(object spawnOperation, string source)
        {
            if (!IsEnabled() || spawnOperation == null)
            {
                return null;
            }

            try
            {
                object player = GetFieldValue(spawnOperation, "Player_0");
                object weapon = GetFieldValue(spawnOperation, "Weapon_0");
                object animator = GetFieldValue(spawnOperation, "FirearmsAnimator_0");

                return Apply(player, weapon, animator, source);
            }
            catch (Exception ex)
            {
                DebugLog(source + " failed: " + ex);
                return null;
            }
        }

        internal static void ApplyFromSpawnOperationPostfix(object spawnOperation, object prefixState, string source)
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
                WeaponAnimationState preservedState = prefixState as WeaponAnimationState;

                if (preservedState != null)
                {
                    if (player != null && weapon != null && animator != null && IsLocalPlayer(player) && IsDeagle(weapon))
                    {
                        ApplyChamberingDrawState(animator, preservedState);
                        DebugLog("Kept Desert Eagle chambering draw from " + source + ". prefix=" + preservedState.ToDebugString() + ", current=" + ReadWeaponAnimationState(weapon).ToDebugString());
                        ScheduleRestore(animator, weapon, source);
                    }

                    return;
                }

                Apply(player, weapon, animator, source);
            }
            catch (Exception ex)
            {
                DebugLog(source + " failed: " + ex);
            }
        }

        private static object Apply(object player, object weapon, object animator, string source)
        {
            if (player == null || weapon == null || animator == null)
            {
                return null;
            }

            if (!IsLocalPlayer(player))
            {
                return null;
            }

            if (!IsDeagle(weapon))
            {
                return null;
            }

            WeaponAnimationState state = ReadWeaponAnimationState(weapon);
            if (ShouldPreserveChamberingDraw(state))
            {
                ApplyChamberingDrawState(animator, state);
                DebugLog("Preserved Desert Eagle chambering draw from " + source + ". " + state.ToDebugString());
                return state;
            }

            InvokeMethod(animator, "SetWeaponLevel", new Type[] { typeof(float) }, new object[] { 3f });
            InvokeMethod(animator, "SetAmmoInChamber", new Type[] { typeof(float) }, new object[] { 1f });
            InvokeMethod(animator, "SetAmmoOnMag", new Type[] { typeof(int) }, new object[] { 1 });

            DebugLog("Applied Desert Eagle special draw animator inputs from " + source + ". " + state.ToDebugString());
            return null;
        }

        internal static void ApplyMasteryFromFirearmController(object firearmController, string source)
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

                if (player == null || weapon == null || animator == null)
                {
                    return;
                }

                if (!IsLocalPlayer(player) || !IsDeagle(weapon))
                {
                    return;
                }

                RestoreMasteryAnimatorState(animator, weapon, source);
            }
            catch (Exception ex)
            {
                DebugLog(source + " failed: " + ex);
            }
        }

        internal static void ProcessPendingRestores()
        {
            if (PendingRestores.Count == 0)
            {
                return;
            }

            float now = Time.unscaledTime;
            for (int i = PendingRestores.Count - 1; i >= 0; i--)
            {
                PendingRestore pending = PendingRestores[i];
                if (pending.DueTime > now)
                {
                    continue;
                }

                PendingRestores.RemoveAt(i);

                try
                {
                    RestoreMasteryAnimatorState(pending.Animator, pending.Weapon, pending.Source + " delayed restore");
                }
                catch (Exception ex)
                {
                    DebugLog(pending.Source + " delayed restore failed: " + ex);
                }
            }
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

        private static WeaponAnimationState ReadWeaponAnimationState(object weapon)
        {
            WeaponAnimationState state = new WeaponAnimationState();

            int chamberCount;
            if (TryInvokeInt(weapon, "get_ChamberAmmoCount", out chamberCount))
            {
                state.ChamberCountKnown = true;
                state.ChamberCount = chamberCount;
            }

            int magazineCount;
            if (TryInvokeInt(weapon, "GetCurrentMagazineCount", out magazineCount))
            {
                state.WeaponMagazineCountKnown = true;
                state.WeaponMagazineCount = magazineCount;
            }

            int alternateMagazineCount;
            if (TryInvokeInt(weapon, "GetCurrentMagazineCount_1", out alternateMagazineCount))
            {
                state.AlternateWeaponMagazineCountKnown = true;
                state.AlternateWeaponMagazineCount = alternateMagazineCount;
            }

            object magazine = InvokeMethod(weapon, "GetCurrentMagazine", Type.EmptyTypes, new object[0]);
            state.MagazineObjectKnown = true;
            state.MagazineInstalled = magazine != null;

            if (magazine != null)
            {
                if (TryInvokeInt(magazine, "get_Count", out magazineCount))
                {
                    state.MagazineCountKnown = true;
                    state.MagazineCount = magazineCount;
                }

                object cartridges = InvokeMethod(magazine, "get_Cartridges", Type.EmptyTypes, new object[0]);
                if (cartridges != null && TryInvokeInt(cartridges, "get_Count", out magazineCount))
                {
                    state.CartridgeSlotCountKnown = true;
                    state.CartridgeSlotCount = magazineCount;
                }

                if (TryGetIntField(magazine, "ObservedMagazineCount", out magazineCount))
                {
                    state.ObservedMagazineCountKnown = true;
                    state.ObservedMagazineCount = magazineCount;
                }
            }

            return state;
        }

        private static bool ShouldPreserveChamberingDraw(WeaponAnimationState state)
        {
            if (Plugin.PreserveEmptyChamberMagazineDraw != null && !Plugin.PreserveEmptyChamberMagazineDraw.Value)
            {
                return false;
            }

            if (state.ChamberCountKnown && state.ChamberCount > 0)
            {
                return false;
            }

            if (!state.ChamberCountKnown && !state.HasAnyMagazineAmmoSignal())
            {
                return false;
            }

            if (state.HasPositiveMagazineAmmoSignal())
            {
                return true;
            }

            // If a magazine is installed but the exact count is unavailable, prefer the vanilla
            // chambering path over accidentally forcing the rare draw on an unloaded chamber.
            return state.MagazineInstalled && !state.HasReliableZeroMagazineAmmoSignal();
        }

        private static void ApplyChamberingDrawState(object animator, WeaponAnimationState state)
        {
            int magazineCount = state.GetBestMagazineCountForAnimator();
            int chamberCount = state.ChamberCountKnown ? state.ChamberCount : 0;

            InvokeMethod(animator, "SetWeaponLevel", new Type[] { typeof(float) }, new object[] { 0f });
            InvokeMethod(animator, "SetAmmoInChamber", new Type[] { typeof(float) }, new object[] { (float)chamberCount });
            InvokeMethod(animator, "SetAmmoOnMag", new Type[] { typeof(int) }, new object[] { magazineCount });
        }

        private static void ScheduleRestore(object animator, object weapon, string source)
        {
            if (animator == null || weapon == null)
            {
                return;
            }

            float delay = 1.25f;
            if (Plugin.RestoreWeaponLevelAfterChamberingDelay != null)
            {
                delay = Math.Max(0.1f, Plugin.RestoreWeaponLevelAfterChamberingDelay.Value);
            }

            for (int i = PendingRestores.Count - 1; i >= 0; i--)
            {
                if (object.ReferenceEquals(PendingRestores[i].Animator, animator))
                {
                    PendingRestores.RemoveAt(i);
                }
            }

            PendingRestores.Add(new PendingRestore(animator, weapon, Time.unscaledTime + delay, source));
            DebugLog("Scheduled Desert Eagle WeaponLevel restore in " + delay + "s from " + source);
        }

        private static void RestoreMasteryAnimatorState(object animator, object weapon, string source)
        {
            if (animator == null || weapon == null || !IsDeagle(weapon))
            {
                return;
            }

            WeaponAnimationState state = ReadWeaponAnimationState(weapon);
            InvokeMethod(animator, "SetWeaponLevel", new Type[] { typeof(float) }, new object[] { 3f });

            if (state.ChamberCountKnown)
            {
                InvokeMethod(animator, "SetAmmoInChamber", new Type[] { typeof(float) }, new object[] { (float)state.ChamberCount });
            }

            InvokeMethod(animator, "SetAmmoOnMag", new Type[] { typeof(int) }, new object[] { state.GetBestMagazineCountForAnimator() });
            DebugLog("Restored Desert Eagle WeaponLevel=3 from " + source + ". " + state.ToDebugString());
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

        private static bool TryGetIntField(object instance, string fieldName, out int value)
        {
            value = 0;

            FieldInfo field = FindField(instance == null ? null : instance.GetType(), fieldName);
            if (field == null)
            {
                return false;
            }

            try
            {
                object result = field.GetValue(instance);
                if (result == null)
                {
                    return false;
                }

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

        private sealed class WeaponAnimationState
        {
            internal bool ChamberCountKnown;
            internal int ChamberCount;
            internal bool MagazineObjectKnown;
            internal bool MagazineInstalled;
            internal bool WeaponMagazineCountKnown;
            internal int WeaponMagazineCount;
            internal bool AlternateWeaponMagazineCountKnown;
            internal int AlternateWeaponMagazineCount;
            internal bool MagazineCountKnown;
            internal int MagazineCount;
            internal bool CartridgeSlotCountKnown;
            internal int CartridgeSlotCount;
            internal bool ObservedMagazineCountKnown;
            internal int ObservedMagazineCount;

            internal bool HasAnyMagazineAmmoSignal()
            {
                return WeaponMagazineCountKnown || AlternateWeaponMagazineCountKnown || MagazineCountKnown || CartridgeSlotCountKnown || ObservedMagazineCountKnown || MagazineInstalled;
            }

            internal bool HasPositiveMagazineAmmoSignal()
            {
                return (WeaponMagazineCountKnown && WeaponMagazineCount > 0)
                    || (AlternateWeaponMagazineCountKnown && AlternateWeaponMagazineCount > 0)
                    || (MagazineCountKnown && MagazineCount > 0)
                    || (CartridgeSlotCountKnown && CartridgeSlotCount > 0)
                    || (ObservedMagazineCountKnown && ObservedMagazineCount > 0);
            }

            internal bool HasReliableZeroMagazineAmmoSignal()
            {
                bool hasCount = WeaponMagazineCountKnown || AlternateWeaponMagazineCountKnown || MagazineCountKnown || CartridgeSlotCountKnown || ObservedMagazineCountKnown;
                if (!hasCount)
                {
                    return false;
                }

                return (!WeaponMagazineCountKnown || WeaponMagazineCount <= 0)
                    && (!AlternateWeaponMagazineCountKnown || AlternateWeaponMagazineCount <= 0)
                    && (!MagazineCountKnown || MagazineCount <= 0)
                    && (!CartridgeSlotCountKnown || CartridgeSlotCount <= 0)
                    && (!ObservedMagazineCountKnown || ObservedMagazineCount <= 0);
            }

            internal int GetBestMagazineCountForAnimator()
            {
                if (MagazineCountKnown)
                {
                    return Math.Max(0, MagazineCount);
                }

                if (CartridgeSlotCountKnown)
                {
                    return Math.Max(0, CartridgeSlotCount);
                }

                if (WeaponMagazineCountKnown)
                {
                    return Math.Max(0, WeaponMagazineCount);
                }

                if (AlternateWeaponMagazineCountKnown)
                {
                    return Math.Max(0, AlternateWeaponMagazineCount);
                }

                if (ObservedMagazineCountKnown)
                {
                    return Math.Max(0, ObservedMagazineCount);
                }

                return MagazineInstalled ? 1 : 0;
            }

            internal string ToDebugString()
            {
                return "chamberKnown=" + ChamberCountKnown
                    + ", chamber=" + ChamberCount
                    + ", magazineObjectKnown=" + MagazineObjectKnown
                    + ", magazineInstalled=" + MagazineInstalled
                    + ", weaponMagKnown=" + WeaponMagazineCountKnown
                    + ", weaponMag=" + WeaponMagazineCount
                    + ", altWeaponMagKnown=" + AlternateWeaponMagazineCountKnown
                    + ", altWeaponMag=" + AlternateWeaponMagazineCount
                    + ", magazineCountKnown=" + MagazineCountKnown
                    + ", magazineCount=" + MagazineCount
                    + ", cartridgeSlotKnown=" + CartridgeSlotCountKnown
                    + ", cartridgeSlot=" + CartridgeSlotCount
                    + ", observedMagKnown=" + ObservedMagazineCountKnown
                    + ", observedMag=" + ObservedMagazineCount;
            }
        }

        private sealed class PendingRestore
        {
            internal readonly object Animator;
            internal readonly object Weapon;
            internal readonly float DueTime;
            internal readonly string Source;

            internal PendingRestore(object animator, object weapon, float dueTime, string source)
            {
                Animator = animator;
                Weapon = weapon;
                DueTime = dueTime;
                Source = source;
            }
        }
    }
}
