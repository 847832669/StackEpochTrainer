using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using CryingSnow.StackCraft;
using UnityEngine;

namespace StackEpochTrainer
{
    internal sealed class RecipeCatalog
    {
        internal static readonly string[] Categories = { "全部", "建造", "材料", "厨艺", "装备", "其他" };
        internal readonly List<Entry> Entries = new List<Entry>();
        internal readonly int SourceCount;
        private readonly Dictionary<RecipeDefinition, List<string>> sources = new Dictionary<RecipeDefinition, List<string>>();
        private readonly CardCatalog cards;

        internal sealed class Entry
        {
            internal RecipeDefinition Definition;
            internal string Title, Outputs, Ingredients, Equipment, Inspiration, Conditions, OutputDescriptions, OutputBonuses, Index;
            internal int Category;
            internal bool HasInspirationSource;
        }

        internal RecipeCatalog(IEnumerable<RecipeDefinition> recipes, IEnumerable<PackDefinition> packs, CardCatalog cards)
        {
            this.cards = cards;
            foreach (PackDefinition pack in packs)
            {
                if (pack == null || pack.Slots == null) continue;
                for (int i = 0; i < pack.Slots.Count; i++)
                {
                    PackSlot slot = pack.Slots[i];
                    if (slot == null) continue;
                    string source = Name(pack) + " · 槽位 " + (i + 1);
                    AddSource(slot.FirstOpenResult as RecipeDefinition, source + "（首次开启）");
                    if (slot.PossibleRecipes == null) continue;
                    foreach (RecipeDefinition recipe in slot.PossibleRecipes)
                        AddSource(recipe, source + (slot.RecipeChance > 0 ? "（随机）" : "（灵光保底）"));
                }
            }

            var unique = new HashSet<RecipeDefinition>();
            foreach (RecipeDefinition recipe in recipes)
                if (recipe != null && unique.Add(recipe)) Entries.Add(BuildEntry(recipe));
            SourceCount = unique.Count;
            Entries.Sort((a, b) => {
                int title = CultureInfo.GetCultureInfo("zh-CN").CompareInfo.Compare(a.Title, b.Title, CompareOptions.IgnoreCase);
                return title != 0 ? title : string.CompareOrdinal(a.Definition.name, b.Definition.name);
            });
        }

        internal IEnumerable<Entry> Filter(string search, int category, bool inspirationOnly)
        {
            string[] words = CardCatalog.SearchWords(search);
            return Entries.Where(entry => (category == 0 || entry.Category == category)
                && (!inspirationOnly || entry.HasInspirationSource)
                && CardCatalog.ContainsAll(entry.Index, words));
        }

        private void AddSource(RecipeDefinition recipe, string source)
        {
            if (recipe == null || !recipe.DiscoverableByInspiration) return;
            List<string> list;
            if (!sources.TryGetValue(recipe, out list)) sources.Add(recipe, list = new List<string>());
            if (!list.Contains(source)) list.Add(source);
        }

        private Entry BuildEntry(RecipeDefinition recipe)
        {
            var entry = new Entry { Definition = recipe };
            entry.Category = Mathf.Clamp((int)recipe.Category + 1, 1, Categories.Length - 1);
            string recipeName = CardCatalog.LocalizedText(() => recipe.DisplayNameLocalized == null || recipe.DisplayNameLocalized.IsEmpty ? null : recipe.DisplayName, recipe.name);
            entry.Title = recipe.ResultingCard == null ? recipeName : Name(recipe.ResultingCard);
            entry.Equipment = recipe.RequiredEquipment == null ? "" : Name(recipe.RequiredEquipment);
            var ingredients = new List<string>();
            if (recipe.RequiredIngredients != null)
            {
                foreach (var ingredient in recipe.RequiredIngredients)
                {
                    if (ingredient.card == null || ingredient.count <= 0) continue;
                    string mode = ingredient.consumptionMode == IngredientConsumption.Keep ? "保留"
                        : ingredient.consumptionMode == IngredientConsumption.Destroy ? "移除" : "消耗次数";
                    if (recipe is HouseBirthRecipe) mode = "保留";
                    if (recipe is GrowthRecipe && !(ingredient.card is GrowerDefinition)) mode = "保留";
                    if (recipe is TravelRecipe) mode = "参与前往";
                    if (recipe is LifeTreeRecipe) mode = "移除";
                    ingredients.Add(Name(ingredient.card) + " ×" + ingredient.count + "（" + mode + "）");
                }
            }
            entry.Ingredients = ingredients.Count == 0 ? "无材料要求记录" : string.Join("\n", ingredients.ToArray());
            var notes = new List<string>();
            var outputCards = new List<CardDefinition>();
            entry.Outputs = DescribeOutputs(recipe, notes, outputCards);
            var outputs = outputCards.Distinct().Select(cards.Get).ToArray();
            string singleTitle = outputs.Length == 1 ? entry.Title : null;
            entry.OutputDescriptions = DescribeOutputCards(outputs, singleTitle, card => card.Description);
            entry.OutputBonuses = DescribeOutputCards(outputs, singleTitle, card => card.Bonuses);
            if (entry.Title == recipe.name && recipe.ResultingCard == null && !entry.Outputs.StartsWith("—"))
                entry.Title = entry.Outputs.Split('\n')[0];
            if (recipe.IsContinuous && recipe.RepeatMode == RecipeRepeatMode.RepeatWhilePossible) notes.Add("材料充足时可重复制作。");
            if (!recipe.AllowExcessIngredients) notes.Add("按配方数量堆叠，避免多余材料。");
            entry.Conditions = string.Join("\n", notes.ToArray());

            List<string> packSources;
            var sourceNotes = new List<string>();
            if (sources.TryGetValue(recipe, out packSources)) sourceNotes.AddRange(packSources);
            if (CanResearch(recipe)) sourceNotes.Add("研究：从符合条件且尚未发现的配方中随机抽取");
            entry.HasInspirationSource = sourceNotes.Count > 0;
            entry.Inspiration = entry.HasInspirationSource ? string.Join("\n", sourceNotes.ToArray())
                : recipe.DiscoverableByInspiration ? "游戏标记为灵光配方，但未在卡包或研究池找到来源。" : "此条目不通过灵光解锁。";
            entry.Index = string.Join("\n", new[] { entry.Title, recipeName, recipe.name, recipe.Id, Categories[entry.Category],
                entry.Ingredients, entry.Equipment, entry.Outputs, entry.Inspiration, entry.Conditions });
            return entry;
        }

        private static string DescribeOutputCards(IEnumerable<CardCatalog.Entry> outputs, string singleTitle, Func<CardCatalog.Entry, string> text)
        {
            var lines = outputs.Select(card => new { card.Name, Body = text(card) }).Where(card => card.Body.Length > 0);
            return string.Join("\n\n", lines.Select(card => singleTitle == card.Name ? card.Body : card.Name + "\n" + card.Body).ToArray());
        }

        private static bool CanResearch(RecipeDefinition recipe)
        {
            return recipe.DiscoverableByInspiration && !(recipe is ResearchRecipe) && !(recipe is GrowthRecipe)
                && !(recipe is ExplorationRecipe) && recipe.ResultingCard != null;
        }

        private string DescribeOutputs(RecipeDefinition recipe, List<string> notes, List<CardDefinition> outputCards)
        {
            var outputs = new List<string>();
            var multiple = recipe as MultiResultRecipe;
            if (multiple != null && multiple.Results != null)
            {
                foreach (var result in multiple.Results) AddCard(outputs, outputCards, result.card, result.count);
            }
            else if (recipe is LifeTreeRecipe)
            {
                AddCard(outputs, outputCards, Field<CardDefinition>(recipe, "characterCard"), 1);
                AddCard(outputs, outputCards, Field<CardDefinition>(recipe, "fruitPulpCard"), 3);
                AddCard(outputs, outputCards, Field<CardDefinition>(recipe, "witheredTreeCard"), 1);
            }
            else if (recipe is WitheredLifeTreeRecipe)
            {
                AddCard(outputs, outputCards, Field<CardDefinition>(recipe, "woodCard"), 1);
            }
            else if (recipe is ExplorationRecipe)
            {
                outputs.Add("随机探索掉落");
                if (recipe.RequiredIngredients != null)
                {
                    var drops = new HashSet<string>();
                    foreach (var ingredient in recipe.RequiredIngredients)
                    {
                        if (ingredient.card == null || ingredient.card.Category != CardCategory.Area || ingredient.card.Loot == null) continue;
                        foreach (var drop in ingredient.card.Loot)
                            if (drop != null && drop.Card != null && drop.Mode == LootDropMode.WeightedRandom && drop.Weight > 0) drops.Add(Name(drop.Card));
                    }
                    if (drops.Count > 0) outputs.Add("可能获得：" + string.Join("、", drops.OrderBy(x => x).ToArray()));
                }
            }
            else if (recipe is FullHealRecipe) outputs.Add("为参与配方的角色恢复生命值");
            else if (recipe is ResearchRecipe) outputs.Add("随机生成未发现的灵光卡；研究池为空时不产出");
            else if (recipe is TravelRecipe)
            {
                outputs.Add("前往其他地图（没有固定卡牌产物）");
                var scenes = Field<List<string>>(recipe, "targetScenes");
                if (scenes != null && scenes.Count > 0) notes.Add("场景轮换：" + string.Join(" → ", scenes.ToArray()));
            }
            else
            {
                AddCard(outputs, outputCards, recipe.ResultingCard, 1);
                if (recipe is HouseBirthRecipe) notes.Add("房屋中须有一名成年男性和一名成年女性；产出为婴儿。");
            }
            return outputs.Count == 0 ? "— 无固定卡牌产物" : string.Join("\n", outputs.ToArray());
        }

        private void AddCard(List<string> lines, List<CardDefinition> outputCards, CardDefinition card, int count)
        {
            if (card == null || count <= 0) return;
            lines.Add(Name(card) + " ×" + count);
            outputCards.Add(card);
        }

        private string Name(CardDefinition card) { return cards.Get(card).Name; }

        private static T Field<T>(RecipeDefinition recipe, string name) where T : class
        {
            FieldInfo field = recipe.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            return field == null ? null : field.GetValue(recipe) as T;
        }
    }
}
