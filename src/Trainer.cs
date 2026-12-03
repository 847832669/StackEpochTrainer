using System;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using CryingSnow.StackCraft;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StackEpochTrainer
{
    [BepInPlugin(PluginId, "StackEpoch Trainer", "1.5.0")]
    [BepInProcess("StackEpoch.exe")]
    public sealed partial class Trainer : BaseUnityPlugin
    {
        public const string PluginId = "local.stackepoch.trainer";
        private static readonly Guid SupportedBuild = new Guid("5901b3c7-959f-40ec-8cdb-ff77fb760089");

        private enum Kind { Attack, CritChance, CritDamage }

        private sealed class TrackedStat
        {
            public readonly Kind Kind;
            public TrackedStat(Kind kind) { Kind = kind; }
        }

        private static readonly ConditionalWeakTable<Stat, TrackedStat> PlayerStats =
            new ConditionalWeakTable<Stat, TrackedStat>();
        private static Func<CardDefinition, CardFaction> resolveFaction;
        private static Trainer active;

        private ConfigEntry<bool> startEnabled, unlockGm;
        private ConfigEntry<float> attackMultiplier;
        private ConfigEntry<int> critChance, critDamage;
        private Harmony harmony;
        private bool enabledInSession;
        private float currentAttack = 1f;
        private int currentChance = -1, currentDamage = -1;
        private float noticeUntil;
        private string notice;
        private bool refreshCards;

        private void Awake()
        {
            if (typeof(CardDefinition).Module.ModuleVersionId != SupportedBuild)
            {
                Logger.LogWarning("Unsupported Assembly-CSharp build. No gameplay hooks were installed.");
                enabled = false;
                return;
            }

            startEnabled = Config.Bind("General", "StartEnabled", false, "Enable trainer on startup; F8 toggles for this session only.");
            unlockGm = Config.Bind("General", "UnlockNativeGM", false, "Unlock the game's native GM panel for this session; open it with F1 or backtick in a game. Restart with this setting off to reset the unlock.");
            attackMultiplier = Config.Bind("Combat", "AttackMultiplier", 2.0f,
                new ConfigDescription("Final player Attack multiplier, including equipment and talents. 1 is unchanged.", new AcceptableValueRange<float>(0f, 100f)));
            critChance = Config.Bind("Combat", "CriticalChancePercent", 100,
                new ConfigDescription("Final player critical chance in percent, after a hit. -1 keeps the game's value.", new AcceptableValueRange<int>(-1, 100)));
            critDamage = Config.Bind("Combat", "CriticalDamagePercent", -1,
                new ConfigDescription("Final player critical damage in percent (150 = 1.5x); -1 keeps the game's value.", new AcceptableValueRange<int>(-1, 1000)));

            try
            {
                MethodInfo faction = AccessTools.DeclaredMethod(typeof(CombatManager), "ResolveCombatFaction", new[] { typeof(CardDefinition) });
                resolveFaction = (Func<CardDefinition, CardFaction>)Delegate.CreateDelegate(typeof(Func<CardDefinition, CardFaction>), faction);
                MethodInfo factory = AccessTools.DeclaredMethod(typeof(CardDefinition), "CreateCombatStats", Type.EmptyTypes);
                MethodInfo getter = AccessTools.DeclaredPropertyGetter(typeof(Stat), "Value");
                if (factory == null || getter == null || factory.ReturnType != typeof(CombatStats) || getter.ReturnType != typeof(int))
                    throw new MissingMethodException("StackEpoch combat hook signatures changed.");
                harmony = new Harmony(PluginId);
                harmony.Patch(factory, postfix: new HarmonyMethod(typeof(Trainer), "TrackStats"));
                harmony.Patch(getter, postfix: new HarmonyMethod(typeof(Trainer), "TuneStat"));
                CharacterPreviewFix.Install(harmony);
                active = this;
                ApplyConfig();
                enabledInSession = startEnabled.Value;
                SceneManager.sceneLoaded += AttachRuntime;
                Logger.LogInfo("Combat hooks ready. Open Trainer in the upper-right corner. F8: toggle; F9: reload config. " + Status());
            }
            catch (Exception error)
            {
                active = null;
                try { if (harmony != null) harmony.UnpatchSelf(); }
                catch (Exception rollbackError) { Logger.LogError(rollbackError); }
                harmony = null;
                enabled = false;
                Logger.LogError(error);
            }
        }

        private void ApplyConfig()
        {
            float multiplier = attackMultiplier.Value;
            currentAttack = float.IsNaN(multiplier) ? 1f : Math.Max(0f, Math.Min(100f, multiplier));
            currentChance = Math.Max(-1, Math.Min(100, critChance.Value));
            currentDamage = Math.Max(-1, Math.Min(1000, critDamage.Value));
            if (unlockGm.Value)
                GMTool.IsOpenGM = true;
        }

        private void AttachRuntime(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= AttachRuntime;
            // This game discards objects created by the preloader before Boot loads.
            var runtimeObject = new GameObject("StackEpochTrainer.Runtime");
            DontDestroyOnLoad(runtimeObject);
            runtimeObject.AddComponent<TrainerRuntime>().Owner = this;
            Logger.LogInfo("Trainer controls attached after scene load: " + scene.name);
        }

        internal void Tick()
        {
            UpdateMenuInput();
            UpdateRecipeCatalog();
            ApplyQueuedHeal();
            if (Input.GetKeyDown(KeyCode.F8)) SetSessionEnabled(!enabledInSession);
            if (Input.GetKeyDown(KeyCode.F9))
            {
                try
                {
                    Config.Reload();
                    ApplyConfig();
                    if (menuOpen) LoadMenuFields();
                    refreshCards = true;
                    Show("Config reloaded | " + Status());
                }
                catch (Exception error)
                {
                    Logger.LogWarning(error);
                    Show("Config reload failed. See LogOutput.log.");
                }
            }
        }

        private void SetSessionEnabled(bool value)
        {
            enabledInSession = value;
            refreshCards = true;
            Show(Status());
        }

        internal void RefreshCards()
        {
            if (!refreshCards) return;
            refreshCards = false;
            CardManager manager = CardManager.Instance;
            if (manager == null) return;
            foreach (CardInstance card in manager.AllCards)
            {
                TrackedStat tracked;
                if (card != null && card.Stats != null && PlayerStats.TryGetValue(card.Stats.Attack, out tracked))
                    card.UpdateStatDisplays();
            }
        }

        private string Status()
        {
            if (!enabledInSession) return "Trainer OFF (vanilla stats)";
            return string.Format(CultureInfo.InvariantCulture, "Trainer ON | ATK x{0:0.##} | CRIT {1} | CRIT DMG {2}",
                currentAttack, FormatPercent(currentChance), FormatPercent(currentDamage));
        }

        private static string FormatPercent(int amount)
        {
            return amount < 0 ? "vanilla" : amount.ToString(CultureInfo.InvariantCulture) + "%";
        }

        private void Show(string text)
        {
            notice = text;
            noticeUntil = Time.realtimeSinceStartup + 3f;
            Logger.LogInfo(text);
        }

        internal void SuspendRuntime()
        {
            ReleaseMenuInput();
        }

        internal void DetachRuntime()
        {
            ReleaseMenuInput();
            if (menuFont != null) Destroy(menuFont);
            if (ReferenceEquals(active, this)) active = null;
            if (harmony != null) harmony.UnpatchSelf();
        }

        private static void TrackStats(CardDefinition __instance, CombatStats __result)
        {
            if (ReferenceEquals(active, null) || __result == null || __instance.IsCombatDecoy || resolveFaction(__instance) != CardFaction.Player)
                return;
            PlayerStats.Add(__result.Attack, new TrackedStat(Kind.Attack));
            PlayerStats.Add(__result.CriticalChance, new TrackedStat(Kind.CritChance));
            PlayerStats.Add(__result.CriticalMultiplier, new TrackedStat(Kind.CritDamage));
        }

        private static void TuneStat(Stat __instance, ref int __result)
        {
            Trainer trainer = active;
            TrackedStat tracked;
            if (ReferenceEquals(trainer, null) || !trainer.enabledInSession || !PlayerStats.TryGetValue(__instance, out tracked))
                return;

            switch (tracked.Kind)
            {
                case Kind.Attack:
                    if (trainer.currentAttack != 1f)
                    {
                        double scaled = Math.Round(__result * (double)trainer.currentAttack, MidpointRounding.ToEven);
                        __result = (int)Math.Max(0, Math.Min(100000, scaled));
                    }
                    break;
                case Kind.CritChance:
                    if (trainer.currentChance >= 0) __result = trainer.currentChance;
                    break;
                case Kind.CritDamage:
                    if (trainer.currentDamage >= 0) __result = trainer.currentDamage;
                    break;
            }
        }
    }
}
