using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx;
using BepInEx.Bootstrap;
using CryingSnow.StackCraft;
using StackEpochTrainer;
using UnityEngine;
using UnityEngine.SceneManagement;

[BepInPlugin("local.stackepoch.healsmoke", "Trainer Heal Smoke Test", "1.0.0")]
[BepInDependency(Trainer.PluginId)]
public sealed class HealProbe : BaseUnityPlugin
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private void Awake() { SceneManager.sceneLoaded += CheckOnTitle; }

    private void CheckOnTitle(Scene title, LoadSceneMode mode)
    {
        if (title.name != "Title") return;
        SceneManager.sceneLoaded -= CheckOnTitle;
        var priorCardManager = CardManager.Instance;
        var priorCombatManager = CombatManager.Instance;
        try
        {
            var trainer = (Trainer)Chainloader.PluginInfos[Trainer.PluginId].Instance;
            SetField(trainer, "enabledInSession", false);
            var manager = NewInactive<CardManager>();
            var combat = NewInactive<CombatManager>();
            SetProperty(typeof(CardManager), null, "Instance", manager);
            SetProperty(typeof(CombatManager), null, "Instance", combat);
            var boardUnit = MakeCard(CardFaction.Player, 4);
            boardUnit.Stats.MaxHealth.AddModifier(new StatModifier(StatType.MaxHealth, 7));
            var combatUnit = MakeCard(CardFaction.Player, 3);
            var enemy = MakeCard(CardFaction.Mob, 4);
            var neutral = MakeCard(CardFaction.Neutral, 4);
            var decoy = MakeCard(CardFaction.Player, 4, true);
            var dead = MakeCard(CardFaction.Player, 0);
            var full = MakeCard(CardFaction.Player, 15);
            var hpLabel = NewInactive<TextMesh>();
            SetField(boardUnit, "healthText", hpLabel);
            var stack = (CardStack)FormatterServices.GetUninitializedObject(typeof(CardStack));
            SetProperty(typeof(CardStack), stack, "Cards", new List<CardInstance> { boardUnit, neutral, decoy, dead, full });
            manager.RegisterStack(stack);
            var task = (CombatTask)FormatterServices.GetUninitializedObject(typeof(CombatTask));
            SetProperty(typeof(CombatTask), task, "Attackers", new List<CardInstance> { boardUnit, combatUnit });
            SetProperty(typeof(CombatTask), task, "Defenders", new List<CardInstance> { enemy });
            ((List<CombatTask>)typeof(CombatManager).GetField("_activeCombats", PrivateInstance).GetValue(combat)).Add(task);

            ClickHeal(trainer);
            Check(boardUnit.CurrentHealth == 4, "healing is unavailable in Title");
            var board = SceneManager.CreateScene("Main");
            Check(SceneManager.SetActiveScene(board), "isolated Main scene made active");
            SetField(manager, "hasPendingSceneCards", true);
            ClickHeal(trainer);
            Check(boardUnit.CurrentHealth == 4, "healing waits for scene cards to be ready");
            SetField(manager, "hasPendingSceneCards", false);
            ClickHeal(trainer);
            Check(boardUnit.CurrentHealth == 22 && hpLabel.text == "22", "board unit refilled to equipment-adjusted max HP and card label updated");
            Check(combatUnit.CurrentHealth == 15, "unit exclusive to ongoing combat was also refilled with combat switch off");
            Check(enemy.CurrentHealth == 4 && neutral.CurrentHealth == 4 && decoy.CurrentHealth == 4, "enemies, neutrals and decoys unchanged");
            Check(dead.CurrentHealth == 0 && full.CurrentHealth == 15, "zero and full HP units unchanged");
            Check(((string)GetField(trainer, "menuMessage")).Contains("2"), "duplicates across board and combat counted only once");
            ClickHeal(trainer);
            Check(!((bool)GetField(trainer, "menuError")), "second click at full HP safely no-ops");
            Logger.LogInfo("HEAL SMOKE PASS");
            Application.Quit(0);
        }
        catch (Exception error)
        {
            Logger.LogError("HEAL SMOKE FAIL: " + error);
            Application.Quit(1);
        }
        finally
        {
            SceneManager.SetActiveScene(title);
            SetProperty(typeof(CardManager), null, "Instance", priorCardManager);
            SetProperty(typeof(CombatManager), null, "Instance", priorCombatManager);
        }
    }

    private static T NewInactive<T>() where T : Component
    {
        var obj = new GameObject("Test: " + typeof(T).Name);
        obj.SetActive(false);
        return obj.AddComponent<T>();
    }

    private static CardInstance MakeCard(CardFaction faction, int health, bool isDecoy = false)
    {
        var definition = ScriptableObject.CreateInstance<CardDefinition>();
        SetField(definition, "faction", faction);
        SetField(definition, "isCombatDecoy", isDecoy);
        var card = NewInactive<CardInstance>();
        SetProperty(typeof(CardInstance), card, "Definition", definition);
        SetProperty(typeof(CardInstance), card, "Stats", definition.CreateCombatStats());
        SetProperty(typeof(CardInstance), card, "CurrentHealth", health);
        return card;
    }

    private static void ClickHeal(Trainer trainer)
    {
        // Exercise the runtime request queued by the button without OS mouse injection.
        SetField(trainer, "healQueued", true);
        typeof(Trainer).GetMethod("ApplyQueuedHeal", PrivateInstance).Invoke(trainer, null);
    }

    private static void SetProperty(Type type, object obj, string prop, object value) { type.GetProperty(prop).SetValue(obj, value, null); }
    private static void SetField(object obj, string name, object value) { obj.GetType().GetField(name, PrivateInstance).SetValue(obj, value); }
    private static object GetField(object obj, string name) { return obj.GetType().GetField(name, PrivateInstance).GetValue(obj); }
    private void Check(bool ok, string test)
    {
        if (!ok) throw new InvalidOperationException(test);
        Logger.LogInfo("PASS: " + test);
    }
}
