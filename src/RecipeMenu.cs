using System;
using System.Collections.Generic;
using System.Globalization;
using CryingSnow.StackCraft;
using UnityEngine;
using UnityEngine.Localization.Settings;

namespace StackEpochTrainer
{
    public sealed partial class Trainer
    {
        private const float RecipePanelWidth = 756f;
        private const float RecipePanelHeight = 579f;
        private const int RecipeRowHeight = 44;
        private bool recipeTab, cardView, recipeLoadRequested, recipeLoadFailed, inspirationOnly;
        private bool recipeFilterDirty = true, cardFilterDirty = true;
        private string recipeQuery = "", cardQuery = "", catalogLocale;
        private int recipeCategory;
        private CardCategory cardCategory;
        private bool cardBonusesOnly;
        private RecipeCatalog recipeCatalog;
        private CardCatalog cardCatalog;
        private readonly List<RecipeCatalog.Entry> matches = new List<RecipeCatalog.Entry>();
        private readonly List<CardCatalog.Entry> cardMatches = new List<CardCatalog.Entry>();
        private RecipeCatalog.Entry selectedRecipe;
        private CardCatalog.Entry selectedCard;
        private Vector2 recipeScroll, recipeDetailScroll, cardScroll, cardDetailScroll;
        private GUIStyle recipeRow, currentRecipeRow, detailHeading, detailBody, rowCategory;

        private void SetRecipeTab(bool value)
        {
            if (recipeTab == value) return;
            recipeTab = value;
            GUI.FocusControl(null);
            if (value && recipeCatalog == null)
            {
                recipeLoadRequested = true;
                recipeLoadFailed = false;
            }
        }

        private void UpdateRecipeCatalog()
        {
            if (!recipeTab || !menuOpen || !IsMenuScene()) return;
            var locale = LocalizationSettings.SelectedLocale;
            if (locale == null) return;
            string localeCode = locale.Identifier.Code;
            if (!recipeLoadRequested && (recipeCatalog == null || catalogLocale == localeCode)) return;
            try
            {
                recipeLoadRequested = false;
                // Localizing cards can finish the scene's pending asset unload. Load recipes afterward.
                var newCards = new CardCatalog(CardDefinitionDatabase.AllCards);
                var packs = Resources.LoadAll<PackDefinition>("Packs");
                var recipes = Resources.LoadAll<RecipeDefinition>("Recipes");
                recipeCatalog = new RecipeCatalog(recipes, packs, newCards);
                cardCatalog = newCards;
                catalogLocale = localeCode;
                recipeLoadFailed = false;
                recipeFilterDirty = cardFilterDirty = true;
                Logger.LogInfo("Inspiration encyclopedia indexed " + recipeCatalog.SourceCount + " recipes and " + cardCatalog.Entries.Count + " cards (" + localeCode + ").");
            }
            catch (Exception error)
            {
                recipeCatalog = null;
                cardCatalog = null;
                recipeLoadFailed = true;
                Logger.LogWarning(error);
            }
        }

        private void SetCardView(bool value)
        {
            if (cardView == value) return;
            cardView = value;
            GUI.FocusControl(null);
        }

        private void DrawRecipes()
        {
            bool drawCards = cardView;
            if (GUI.Button(new Rect(18, 102, 104, 27), "合成配方", drawCards ? menuButton : ActiveTabStyle())) SetCardView(false);
            if (GUI.Button(new Rect(131, 102, 104, 27), "物品简介", drawCards ? ActiveTabStyle() : menuButton)) SetCardView(true);
            GUI.Label(new Rect(18, 135, 650, 23), drawCards
                ? "按卡牌名、类别、简介或加成查找（多个关键词用空格分隔）"
                : "查找配方、产物、材料或卡包（多个关键词用空格分隔）", menuHint);
            string oldQuery = drawCards ? cardQuery : recipeQuery;
            string query = GUI.TextField(new Rect(18, 160, 536, 31), oldQuery, 140, menuField);
            if (GUI.Button(new Rect(563, 160, 70, 31), "清空", menuButton))
            {
                query = "";
                GUI.FocusControl(null);
            }
            if (query != oldQuery)
            {
                if (drawCards) { cardQuery = query; cardFilterDirty = true; }
                else { recipeQuery = query; recipeFilterDirty = true; }
            }
            if (GUI.Button(new Rect(642, 160, 96, 31), "重载数据", menuButton))
            {
                recipeLoadRequested = true;
                recipeLoadFailed = false;
            }
            if (recipeCatalog == null || cardCatalog == null)
            {
                GUI.Label(new Rect(18, 231, 720, 31), recipeLoadFailed ? "百科读取失败，请点击重载数据。" : "正在读取游戏百科数据…", menuLabel);
                return;
            }
            if (drawCards) DrawCardFilters();
            else DrawRecipeFilters();
            int summaryY = drawCards ? 264 : 235;
            int contentY = drawCards ? 297 : 268;
            Rect list = new Rect(18, contentY, 287, 560 - contentY);
            Rect details = new Rect(318, contentY, 420, 560 - contentY);
            Fill(new Rect(list.x, list.y - 1, list.width, 1), PanelBorder);
            Fill(new Rect(details.x, details.y - 1, details.width, 1), PanelBorder);
            EnsureRecipeStyles();
            if (drawCards)
            {
                if (cardFilterDirty)
                {
                    cardFilterDirty = false;
                    SetMatches(cardMatches, cardCatalog.Filter(cardQuery, cardCategory, cardBonusesOnly), ref selectedCard, ref cardScroll, ref cardDetailScroll);
                }
                DrawSummary(summaryY, cardMatches.Count, cardCatalog.Entries.Count);
                if (cardMatches.Count == 0) { DrawEmpty(list, "没有匹配的卡牌"); return; }
                DrawCatalogList(list, cardMatches, ref selectedCard, ref cardScroll, ref cardDetailScroll, card => card.Name, card => card.Category);
                var parts = new List<KeyValuePair<string, string>>(2);
                parts.Add(new KeyValuePair<string, string>("游戏内简介",
                    selectedCard.Description.Length == 0 ? "游戏未提供简介。" : selectedCard.Description));
                if (selectedCard.Bonuses.Length != 0) parts.Add(new KeyValuePair<string, string>("加成与特性", selectedCard.Bonuses));
                DrawDetails(details, selectedCard.Name + "  /  " + selectedCard.Category, "", parts, ref cardDetailScroll);
            }
            else
            {
                if (recipeFilterDirty)
                {
                    recipeFilterDirty = false;
                    SetMatches(matches, recipeCatalog.Filter(recipeQuery, recipeCategory, inspirationOnly), ref selectedRecipe, ref recipeScroll, ref recipeDetailScroll);
                }
                DrawSummary(summaryY, matches.Count, recipeCatalog.SourceCount);
                if (matches.Count == 0) { DrawEmpty(list, "没有匹配的配方"); return; }
                DrawCatalogList(list, matches, ref selectedRecipe, ref recipeScroll, ref recipeDetailScroll, entry => entry.Title,
                    entry => RecipeCatalog.Categories[entry.Category] + (entry.HasInspirationSource ? " · 灵光" : ""));
                DrawRecipeDetails(details, selectedRecipe);
            }
        }

        private void DrawCardFilters()
        {
            const int columns = 7, pitch = 103;
            for (int i = 0; i < cardCatalog.Categories.Length; i++)
            {
                var category = cardCatalog.Categories[i];
                var rect = new Rect(18 + (i % columns) * pitch, 200 + (i / columns) * 31, 97, 26);
                if (GUI.Button(rect, cardCatalog.CategoryName(category), category == cardCategory ? ActiveTabStyle() : menuButton) && category != cardCategory)
                {
                    cardCategory = category;
                    cardFilterDirty = true;
                    GUI.FocusControl(null);
                }
            }
            bool bonusesOnly = GUI.Toggle(new Rect(18 + 6 * pitch, 231, 100, 26), cardBonusesOnly, "仅看加成", MakeToggleStyle());
            if (bonusesOnly != cardBonusesOnly)
            {
                cardBonusesOnly = bonusesOnly;
                cardFilterDirty = true;
            }
        }

        private void DrawRecipeFilters()
        {
            for (int i = 0; i < RecipeCatalog.Categories.Length; i++)
            {
                if (GUI.Button(new Rect(18 + i * 62, 201, 56, 27), RecipeCatalog.Categories[i], i == recipeCategory ? ActiveTabStyle() : menuButton) && i != recipeCategory)
                {
                    recipeCategory = i;
                    recipeFilterDirty = true;
                }
            }
            bool inspire = GUI.Toggle(new Rect(410, 201, 206, 27), inspirationOnly, "仅可通过灵光获取", MakeToggleStyle());
            if (inspire != inspirationOnly) { inspirationOnly = inspire; recipeFilterDirty = true; }
        }

        private void DrawSummary(int y, int hitCount, int totalCount)
        {
            GUI.Label(new Rect(18, y, 302, 26), "显示 " + hitCount + " / " + totalCount + " 条 · 含未解锁", menuHint);
        }

        private void DrawEmpty(Rect list, string text)
        {
            GUI.Label(new Rect(list.x + 8, list.y + 8, list.width - 16, 30), text, menuLabel);
        }

        private static void SetMatches<T>(List<T> results, IEnumerable<T> filtered, ref T selected, ref Vector2 scroll, ref Vector2 detailScroll) where T : class
        {
            results.Clear();
            results.AddRange(filtered);
            scroll = Vector2.zero;
            if (selected != null && results.Contains(selected)) return;
            selected = results.Count == 0 ? null : results[0];
            detailScroll = Vector2.zero;
        }

        private void EnsureRecipeStyles()
        {
            if (recipeRow != null) return;
            recipeRow = new GUIStyle(menuButton) { alignment = TextAnchor.UpperLeft, clipping = TextClipping.Clip,
                padding = new RectOffset(10, 10, 4, 0) };
            currentRecipeRow = new GUIStyle(recipeRow) { fontStyle = FontStyle.Bold };
            currentRecipeRow.normal.textColor = Accent;
            rowCategory = new GUIStyle(menuHint) { fontSize = 11 };
            detailHeading = new GUIStyle(menuLabel) { fontStyle = FontStyle.Bold, wordWrap = true };
            detailHeading.normal.textColor = Accent;
            detailBody = new GUIStyle(menuLabel) { wordWrap = true, richText = false, fontSize = 14 };
        }

        private void DrawCatalogList<T>(Rect box, List<T> entries, ref T selected, ref Vector2 scroll, ref Vector2 detailScroll,
            Func<T, string> title, Func<T, string> subtitle) where T : class
        {
            int width = (int)box.width - 18;
            scroll = GUI.BeginScrollView(box, scroll, new Rect(0, 0, width, entries.Count * RecipeRowHeight + 2), false, true);
            try
            {
                int first = Mathf.Clamp(Mathf.FloorToInt(scroll.y / RecipeRowHeight), 0, entries.Count - 1);
                int last = Mathf.Min(entries.Count, first + Mathf.CeilToInt(box.height / RecipeRowHeight) + 2);
                for (int i = first; i < last; i++)
                {
                    var entry = entries[i];
                    int y = i * RecipeRowHeight + 2;
                    bool isSelected = entry == selected;
                    if (GUI.Button(new Rect(0, y, width - 3, RecipeRowHeight - 3), title(entry), isSelected ? currentRecipeRow : recipeRow) && !isSelected)
                    {
                        selected = entry;
                        detailScroll = Vector2.zero;
                    }
                    GUI.Label(new Rect(10, y + 22, width - 23, 15), subtitle(entry), rowCategory);
                }
            }
            finally { GUI.EndScrollView(); }
        }

        private void DrawRecipeDetails(Rect box, RecipeCatalog.Entry entry)
        {
            var parts = new List<KeyValuePair<string, string>>(7);
            parts.Add(new KeyValuePair<string, string>("材料", entry.Ingredients));
            parts.Add(new KeyValuePair<string, string>("产物 / 效果", entry.Outputs));
            if (entry.OutputDescriptions.Length != 0) parts.Add(new KeyValuePair<string, string>("产物简介", entry.OutputDescriptions));
            if (entry.OutputBonuses.Length != 0) parts.Add(new KeyValuePair<string, string>("产物加成与特性", entry.OutputBonuses));
            if (entry.Equipment.Length != 0) parts.Add(new KeyValuePair<string, string>("需装备", entry.Equipment));
            parts.Add(new KeyValuePair<string, string>("灵光来源", entry.Inspiration));
            if (entry.Conditions.Length != 0) parts.Add(new KeyValuePair<string, string>("制作提示", entry.Conditions));
            string header = entry.Title + "  /  " + RecipeCatalog.Categories[entry.Category];
            string duration = entry.Definition.CraftingDuration.ToString("0.##", CultureInfo.InvariantCulture) + " 秒（基础耗时）";
            DrawDetails(box, header, duration, parts, ref recipeDetailScroll);
        }

        private void DrawDetails(Rect box, string header, string subhead, IList<KeyValuePair<string, string>> parts, ref Vector2 scroll)
        {
            float width = box.width - 28;
            float headerHeight = Height(detailHeading, header, width);
            float subheadHeight = subhead.Length == 0 ? 0 : Height(menuHint, subhead, width);
            float totalHeight = 14 + headerHeight + subheadHeight;
            foreach (var part in parts) totalHeight += Height(detailHeading, part.Key, width) + Height(detailBody, part.Value, width) + 9;
            scroll = GUI.BeginScrollView(box, scroll, new Rect(0, 0, box.width - 18, totalHeight), false, true);
            try
            {
                float y = 6;
                GUI.Label(new Rect(4, y, width, headerHeight), header, detailHeading);
                y += headerHeight;
                if (subheadHeight != 0) GUI.Label(new Rect(4, y, width, subheadHeight), subhead, menuHint);
                y += subheadHeight + 8;
                foreach (var part in parts)
                {
                    float heading = Height(detailHeading, part.Key, width);
                    float body = Height(detailBody, part.Value, width);
                    GUI.Label(new Rect(4, y, width, heading), part.Key, detailHeading);
                    y += heading;
                    GUI.Label(new Rect(4, y, width, body), part.Value, detailBody);
                    y += body + 9;
                }
            }
            finally { GUI.EndScrollView(); }
        }

        private static float Height(GUIStyle style, string text, float width)
        {
            return Mathf.Ceil(style.CalcHeight(new GUIContent(text), width));
        }
    }
}
