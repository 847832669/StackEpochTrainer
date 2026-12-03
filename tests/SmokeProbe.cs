using System;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx;
using BepInEx.Bootstrap;
using CryingSnow.StackCraft;
using StackEpochTrainer;
using UnityEngine;

[BepInPlugin("local.stackepoch.smoke", "Trainer Smoke Test", "1.0.0")]
[BepInDependency(Trainer.PluginId)]
public sealed class SmokeProbe : BaseUnityPlugin
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private void Awake()
    {
        try
        {
            var trainer = (Trainer)Chainloader.PluginInfos[Trainer.PluginId].Instance;
            var player = MakeDefinition(CardFaction.Player, 12);
            var enemy = MakeDefinition(CardFaction.Mob, 12);
            var decoy = MakeDefinition(CardFaction.Player, 12);
            SetField(decoy, "isCombatDecoy", true);
            var p = player.CreateCombatStats();
            var e = enemy.CreateCombatStats();
            var d = decoy.CreateCombatStats();
            p.Attack.AddModifier(new StatModifier(StatType.Attack, 3));
            Check(p.Attack.Value == 15 && p.CriticalChance.Value == 5 && p.CriticalMultiplier.Value == 150, "vanilla while off");
            SetField(trainer, "enabledInSession", true);
            Check(p.Attack.Value == 30 && p.CriticalChance.Value == 100 && p.CriticalMultiplier.Value == 200, "trainer enabled");
            Check(e.Attack.Value == 12 && e.CriticalChance.Value == 5 && e.CriticalMultiplier.Value == 150, "enemy unchanged");
            Check(d.Attack.Value == 12 && d.CriticalChance.Value == 5 && d.CriticalMultiplier.Value == 150, "decoy unchanged");
            Check(p.Defense.Value == 4 && p.MaxHealth.Value == 15, "unrelated stats unchanged");

            var task = (CombatTask)FormatterServices.GetUninitializedObject(typeof(CombatTask));
            var resolve = typeof(CombatTask).GetMethod("ResolveAttack", PrivateInstance);
            var attacker = MakeCard(player, p);
            var defender = MakeCard(enemy, e);
            bool landed = false;
            for (int i = 0; i < 24; i++)
            {
                var hit = (HitResult)resolve.Invoke(task, new object[] { attacker, defender });
                if (hit.Type == HitType.Miss) continue;
                Check(hit.Type == HitType.Critical && hit.Damage == 52, "actual ResolveAttack returns critical for 52 HP");
                landed = true;
                break;
            }
            Check(landed, "at least one landed hit");
            SetField(trainer, "enabledInSession", false);
            Check(p.Attack.Value == 15 && p.CriticalChance.Value == 5 && p.CriticalMultiplier.Value == 150, "existing card restored on disable");

            GMTool.IsOpenGM = false;
            var unlock = new GameObject("Smoke: GM native unlock").AddComponent<TitleGMUnlock>();
            for (int i = 0; i < 9; i++) unlock.OnPointerClick(null);
            Check(!GMTool.IsOpenGM, "native GM locked at 9 clicks");
            unlock.OnPointerClick(null);
            Check(GMTool.IsOpenGM, "native GM unlocked at 10 clicks");
            GMTool.IsOpenGM = false;
            Logger.LogInfo("SMOKE PASS");
            Application.Quit(0);
        }
        catch (Exception ex)
        {
            Logger.LogError("SMOKE FAIL: " + ex);
            Application.Quit(1);
        }
    }

    private CardDefinition MakeDefinition(CardFaction faction, int attack)
    {
        var definition = ScriptableObject.CreateInstance<CardDefinition>();
        SetField(definition, "faction", faction);
        SetField(definition, "attack", attack);
        SetField(definition, "defense", 4);
        return definition;
    }

    private static CardInstance MakeCard(CardDefinition definition, CombatStats stats)
    {
        var obj = new GameObject("Smoke: synthetic combatant");
        obj.SetActive(false);
        var card = obj.AddComponent<CardInstance>();
        typeof(CardInstance).GetProperty("Definition").SetValue(card, definition, null);
        typeof(CardInstance).GetProperty("Stats").SetValue(card, stats, null);
        return card;
    }

    private static void SetField(object obj, string name, object value)
    {
        obj.GetType().GetField(name, PrivateInstance).SetValue(obj, value);
    }

    private void Check(bool ok, string test)
    {
        if (!ok) throw new InvalidOperationException(test);
        Logger.LogInfo("PASS: " + test);
    }
}
