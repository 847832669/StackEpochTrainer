using System;
using System.Collections.Generic;
using CryingSnow.StackCraft;
using HarmonyLib;
using UnityEngine.SceneManagement;

namespace StackEpochTrainer
{
    public sealed partial class Trainer
    {
        private bool healQueued;

        private static bool CanHealPlayers(CardManager manager)
        {
            string scene = SceneManager.GetActiveScene().name;
            return (scene == "Main" || scene == "GoblinNest") && manager != null && !manager.HasPendingSceneCards;
        }

        private void ApplyQueuedHeal()
        {
            if (!healQueued) return;
            healQueued = false;

            CardManager manager = CardManager.Instance;
            if (!CanHealPlayers(manager))
            {
                SetMenuError("进入存档后才能加血。");
                return;
            }
            try
            {
                int count = RestorePlayerHealth(manager.AllCards);
                menuError = false;
                menuMessage = count > 0 ? "已回满 " + count + " 个己方单位的血量。" : "没有需要加血的己方单位。";
                Logger.LogInfo("Full heal: restored " + count + " player unit(s).");
            }
            catch (Exception error)
            {
                SetMenuError("加血未完成，请查看 BepInEx 日志。");
                Logger.LogWarning(error);
            }
        }

        private static int RestorePlayerHealth(IEnumerable<CardInstance> cards)
        {
            // The normal Heal method applies received-healing modifiers. This explicit refill
            // uses the game's current max HP, then refreshes the same display as Heal.
            var setter = AccessTools.DeclaredPropertySetter(typeof(CardInstance), "CurrentHealth");
            var setHealth = (Action<CardInstance, int>)Delegate.CreateDelegate(typeof(Action<CardInstance, int>), setter);
            int count = 0;
            foreach (CardInstance card in cards)
            {
                if (card == null || card.CurrentHealth <= 0 || card.Stats == null || card.Stats.MaxHealth == null)
                    continue;
                CardDefinition definition = card.Definition;
                if (definition == null || definition.Faction != CardFaction.Player || definition.IsCombatDecoy)
                    continue;
                int maximum = card.Stats.MaxHealth.Value;
                if (card.CurrentHealth >= maximum) continue;
                setHealth(card, maximum);
                card.UpdateStatDisplays();
                count++;
            }
            return count;
        }
    }
}
