using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using CryingSnow.StackCraft;

namespace StackEpochTrainer
{
    internal sealed class CardCatalog
    {
        private static readonly Regex LineBreaks = new Regex(@"<br\s*/?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex RichTextTags = new Regex(@"</?[a-z][a-z0-9-]*(?:[\s=][^<>]*?)?\s*/?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Func<CardCategory, string> NativeCategoryName = (Func<CardCategory, string>)Delegate.CreateDelegate(
            typeof(Func<CardCategory, string>), typeof(CardEncyclopediaUI).GetMethod("GetCategoryDisplayName", BindingFlags.Static | BindingFlags.NonPublic));
        private readonly Dictionary<CardCategory, string> categoryNames = new Dictionary<CardCategory, string>();
        internal readonly CardCategory[] Categories = (CardCategory[])Enum.GetValues(typeof(CardCategory));
        private readonly Dictionary<CardDefinition, Entry> entriesByCard = new Dictionary<CardDefinition, Entry>();
        internal readonly List<Entry> Entries = new List<Entry>();

        internal sealed class Entry
        {
            internal CardCategory CategoryId;
            internal string Name, Category, Description, Bonuses, Index;
        }

        internal CardCatalog(IEnumerable<CardDefinition> cards)
        {
            foreach (CardCategory category in Categories)
                categoryNames.Add(category, category == CardCategory.None ? "全部" : LocalizedText(() => NativeCategoryName(category), category.ToString()));
            var seen = new HashSet<CardDefinition>();
            foreach (CardDefinition card in cards)
            {
                if (card == null || card.Category == CardCategory.None || card.name == "Card_juese1" || card.name == "Card_ma" || !seen.Add(card))
                    continue;
                Entries.Add(Get(card));
            }
            Entries.Sort((a, b) =>
            {
                int category = a.CategoryId.CompareTo(b.CategoryId);
                return category != 0 ? category : StringComparer.CurrentCulture.Compare(a.Name, b.Name);
            });
        }

        internal Entry Get(CardDefinition card)
        {
            Entry entry;
            if (entriesByCard.TryGetValue(card, out entry)) return entry;
            entry = new Entry
            {
                Name = LocalizedText(() => card.DisplayName, card.name),
                CategoryId = card.Category,
                Category = card.Category == CardCategory.None ? card.Category.ToString() : CategoryName(card.Category),
                Description = CleanDescription(LocalizedText(() => card.Description, "")),
                Bonuses = BuildBonuses(card)
            };
            entry.Index = string.Join("\n", new[] { entry.Name, card.Id, card.name, entry.Category, entry.Description, entry.Bonuses });
            entriesByCard.Add(card, entry);
            return entry;
        }

        private static string BuildBonuses(CardDefinition card)
        {
            var lines = new List<string>(3);
            AddCleanBonus(lines, LocalizedText(() => CardInstance.BuildEquipmentModifierInfo(card), ""));
            AddCleanBonus(lines, BuildTraitText(card.EquipmentTraits));
            if (card.CardLimitBoost > 0)
                AddCleanBonus(lines, LocalizedText(() => Localization.Format("CardInstance_CardLimit", card.CardLimitBoost), "卡牌上限 +" + card.CardLimitBoost));
            return string.Join("\n\n", lines.ToArray());
        }

        private static string BuildTraitText(IReadOnlyList<TalentDefinition> traits)
        {
            if (traits == null || traits.Count == 0) return "";
            // Some bundled traits have no localization reference; a blank trait must not hide the others.
            var lines = new List<string>();
            var ids = new HashSet<int>();
            foreach (var trait in traits)
            {
                if (trait == null || !ids.Add(trait.Id)) continue;
                string name = trait.DisplayNameLocalized == null || trait.DisplayNameLocalized.IsEmpty ? "" : LocalizedText(() => trait.DisplayName, "");
                string description = trait.DescriptionLocalized == null || trait.DescriptionLocalized.IsEmpty ? "" : LocalizedText(() => trait.Description, "");
                if (name.Length == 0 && description.Length == 0) continue;
                lines.Add(name.Length == 0 ? description : description.Length == 0 ? name : name + "·" + description);
            }
            return lines.Count == 0 ? "" : LocalizedText(() => Localization.Get("EquipmentTraitInfoPrefix"), "装备特性：")
                + string.Join("<br>", lines.ToArray());
        }

        private static void AddCleanBonus(List<string> lines, string bonus)
        {
            string cleaned = CleanDescription(bonus);
            if (cleaned.Length > 0) lines.Add(cleaned);
        }

        internal string CategoryName(CardCategory category)
        {
            string name;
            return categoryNames.TryGetValue(category, out name) ? name : category.ToString();
        }

        internal IEnumerable<Entry> Filter(string query, CardCategory category, bool bonusesOnly)
        {
            var words = SearchWords(query);
            return Entries.Where(entry => (category == CardCategory.None || entry.CategoryId == category)
                && (!bonusesOnly || entry.Bonuses.Length != 0) && ContainsAll(entry.Index, words));
        }

        internal static string[] SearchWords(string query)
        {
            return (query ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        }

        internal static bool ContainsAll(string index, string[] words)
        {
            var comparer = CultureInfo.CurrentCulture.CompareInfo;
            return words.All(word => comparer.IndexOf(index, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreWidth) >= 0);
        }

        internal static string LocalizedText(Func<string> getText, string fallback)
        {
            try
            {
                string text = getText();
                if (!string.IsNullOrWhiteSpace(text) && !text.StartsWith("No translation found", StringComparison.OrdinalIgnoreCase)) return text.Trim();
            }
            catch (InvalidOperationException) { }
            catch (ArgumentException) { }
            return fallback;
        }

        private static string CleanDescription(string description)
        {
            // The game's card panel uses TextMesh Pro. Preserve its line breaks but not layout/formatting tags.
            return RichTextTags.Replace(LineBreaks.Replace(description, "\n"), "").Trim();
        }
    }
}
