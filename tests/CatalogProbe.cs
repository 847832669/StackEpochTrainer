using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using CryingSnow.StackCraft;
using StackEpochTrainer;
using UnityEngine;
using UnityEngine.SceneManagement;

[BepInPlugin("local.stackepoch.catalogsmoke", "Trainer Catalog Smoke Test", "1.0.0")]
[BepInDependency(Trainer.PluginId)]
public sealed class CatalogProbe : BaseUnityPlugin
{
    private const BindingFlags InstanceFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private Trainer trainer;
    private void Awake() { SceneManager.sceneLoaded += OnSceneLoaded; }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "Title") return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        trainer = (Trainer)Chainloader.PluginInfos[Trainer.PluginId].Instance;
        var driver = new GameObject("Catalog test runner").AddComponent<CatalogProbeDriver>();
        driver.StartCoroutine(Run());
    }

    private IEnumerator Run()
    {
        Set("menuOpen", true);
        Set("recipeTab", true);
        Set("recipeLoadRequested", true);
        float deadline = Time.realtimeSinceStartup + 30f;
        while (Get("recipeCatalog") == null && Time.realtimeSinceStartup < deadline) yield return null;
        Set("recipeQuery", "伐木场 木材");
        Set("recipeFilterDirty", true);
        for (int i = 0; i < 6; i++) yield return new WaitForEndOfFrame();

        try
        {
            var recipeCatalog = Get("recipeCatalog");
            var cardCatalog = Get("cardCatalog");
            Check(recipeCatalog != null && cardCatalog != null, "both catalogs loaded while on the title screen");
            Check((int)Field(recipeCatalog, "SourceCount") == 241, "all 241 existing recipe entries still indexed");
            var recipeHits = Entries(Get("matches"));
            Check(recipeHits.Length == 2, "existing recipe search still returns two matches for 伐木场 木材");
            var sawmill = recipeHits.Single(entry => (string)Field(entry, "Title") == "伐木场");
            var sawmillDefinition = ((RecipeDefinition)Field(sawmill, "Definition")).ResultingCard;
            var cleanDescription = cardCatalog.GetType().GetMethod("CleanDescription", BindingFlags.Static | BindingFlags.NonPublic);
            Func<string, string> clean = text => (string)cleanDescription.Invoke(null, new object[] { text });
            string original = clean(sawmillDefinition.Description);
            Check(original.Length > 0 && (string)Field(sawmill, "OutputDescriptions") == original, "sawmill output description equals the game's localized original");
            Check(clean("<color=#ffffff>第一段</color><br><br/>第二段") == "第一段\n\n第二段", "rich text tags removed without losing paragraphs");

            var cards = Entries(Field(cardCatalog, "Entries"));
            var recipes = Entries(Field(recipeCatalog, "Entries"));
            var craftable = recipes.Select(entry => ((RecipeDefinition)Field(entry, "Definition")).ResultingCard).Where(card => card != null).ToArray();
            var offRecipe = CardDefinitionDatabase.AllCards.First(card => card != null && card.Category == CardCategory.Resource
                && !craftable.Contains(card) && !string.IsNullOrEmpty(card.DisplayName) && !string.IsNullOrEmpty(card.Description)
                && cards.Any(entry => (string)Field(entry, "Name") == card.DisplayName && (string)Field(entry, "Description") == clean(card.Description)));
            Check(cards.Count(card => ((string)Field(card, "Description")).Length > 0) > 100, "card catalog has real descriptions, including a non-craftable resource: " + offRecipe.DisplayName);
            Check(cards.Length == 211, "all 211 native card entries still indexed");
            var nativeName = typeof(CardEncyclopediaUI).GetMethod("GetCategoryDisplayName", BindingFlags.Static | BindingFlags.NonPublic);
            var categoryName = cardCatalog.GetType().GetMethod("CategoryName", InstanceFlags);
            var nativeCategories = (CardCategory[])Enum.GetValues(typeof(CardCategory));
            Check(((CardCategory[])Field(cardCatalog, "Categories")).SequenceEqual(nativeCategories)
                && nativeCategories.Skip(1).All(category => (string)nativeName.Invoke(null, new object[] { category }) == (string)categoryName.Invoke(cardCatalog, new object[] { category })),
                "all 12 category names and ordering match the native encyclopedia: " + string.Join("、", nativeCategories.Skip(1).Select(category => (string)categoryName.Invoke(cardCatalog, new object[] { category })).ToArray()));
            var categoryIds = cards.Select(card => (CardCategory)Field(card, "CategoryId")).ToArray();
            Check(categoryIds.SequenceEqual(categoryIds.OrderBy(category => category)), "all-cards list groups cards by native category order");

            var bonusesRecipe = recipes.First(entry =>
            {
                var output = ((RecipeDefinition)Field(entry, "Definition")).ResultingCard;
                return output != null && output.Category == CardCategory.Equipment
                    && !string.IsNullOrEmpty(CardInstance.BuildEquipmentModifierInfo(output)) && ((string)Field(entry, "OutputBonuses")).Length > 0;
            });
            var equipment = ((RecipeDefinition)Field(bonusesRecipe, "Definition")).ResultingCard;
            string statText = clean(CardInstance.BuildEquipmentModifierInfo(equipment));
            var equipmentEntry = cards.Single(entry => (string)Field(entry, "Name") == equipment.DisplayName && ((string)Field(entry, "Bonuses")).Contains(statText));
            Check(((string)Field(bonusesRecipe, "OutputBonuses")).Contains(statText), equipment.DisplayName + " shows native modifiers in both the card and recipe: " + statText.Replace("\n", " / "));
            var traitCard = CardDefinitionDatabase.AllCards.First(card => SafeNativeTraitText(card).Length != 0);
            string traitText = clean(SafeNativeTraitText(traitCard));
            Check(cards.Any(entry => (string)Field(entry, "Name") == traitCard.DisplayName && ((string)Field(entry, "Bonuses")).Contains(traitText)),
                traitCard.DisplayName + " shows the game's equipment trait");
            var limitCard = CardDefinitionDatabase.AllCards.First(card => card.CardLimitBoost > 0);
            Check(cards.Any(entry => (string)Field(entry, "Name") == limitCard.DisplayName && ((string)Field(entry, "Bonuses")).Contains(clean(Localization.Format("CardInstance_CardLimit", limitCard.CardLimitBoost)))),
                limitCard.DisplayName + " shows its native card limit bonus");
            var synthetic = ScriptableObject.CreateInstance<CardDefinition>();
            typeof(CardDefinition).GetField("statModifiers", InstanceFlags).SetValue(synthetic, new System.Collections.Generic.List<StatModifier>
                { new StatModifier(StatType.Attack, 5), new StatModifier(StatType.Defense, -2) });
            string signed = (string)Field(cardCatalog.GetType().GetMethod("Get", InstanceFlags).Invoke(cardCatalog, new object[] { synthetic }), "Bonuses");
            Check(signed.Contains("+5") && signed.Contains("-2"), "positive and negative modifiers retain their signs");
            Destroy(synthetic);

            var filter = cardCatalog.GetType().GetMethod("Filter", InstanceFlags);
            var bonusCards = Entries(filter.Invoke(cardCatalog, new object[] { "", CardCategory.None, true }));
            Check(bonusCards.Length > 0 && bonusCards.Length < cards.Length && bonusCards.All(card => ((string)Field(card, "Bonuses")).Length > 0), "bonus-only filter excludes cards without bonuses");
            var statKeyword = statText.Split('\n').Last().Split(' ')[0];
            var equipmentHits = Entries(filter.Invoke(cardCatalog, new object[] { equipment.DisplayName + " " + statKeyword, CardCategory.Equipment, true }));
            Check(equipmentHits.Contains(equipmentEntry) && equipmentHits.All(card => (CardCategory)Field(card, "CategoryId") == CardCategory.Equipment),
                "category, bonus-only filter and bonus keyword work together");
            Check(Entries(filter.Invoke(cardCatalog, new object[] { equipment.DisplayName, CardCategory.Resource, false })).All(card => (CardCategory)Field(card, "CategoryId") == CardCategory.Resource),
                "category never leaks entries from other categories");
            Set("cardView", true);
            Set("cardCategory", CardCategory.Resource);
            Set("cardQuery", offRecipe.DisplayName + " " + clean(offRecipe.Description).Substring(0, 3));
            Set("cardFilterDirty", true);
        }
        catch (Exception error) { Fail(error); yield break; }

        for (int i = 0; i < 6; i++) yield return new WaitForEndOfFrame();
        try
        {
            Check(Entries(Get("cardMatches")).Length > 0 && Get("selectedCard") != null, "item view rendered results from a combined name and description search");
            Check((string)Get("recipeQuery") == "伐木场 木材", "item and recipe searches are independent");
            Logger.LogInfo("CATALOG SMOKE PASS");
            Application.Quit(0);
        }
        catch (Exception error) { Fail(error); }
    }

    private static string SafeNativeTraitText(CardDefinition card)
    {
        try { return CardInstance.BuildEquipmentTraitInfo(card); }
        catch (ArgumentException) { return ""; }
    }

    private static object[] Entries(object list) { return ((IEnumerable)list).Cast<object>().ToArray(); }
    private static object Field(object obj, string name) { return obj.GetType().GetField(name, InstanceFlags).GetValue(obj); }
    private object Get(string name) { return Field(trainer, name); }
    private void Set(string name, object value) { typeof(Trainer).GetField(name, InstanceFlags).SetValue(trainer, value); }
    private void Check(bool condition, string check)
    {
        if (!condition) throw new InvalidOperationException(check);
        Logger.LogInfo("PASS: " + check);
    }
    private void Fail(Exception error) { Logger.LogError("CATALOG SMOKE FAIL: " + error); Application.Quit(1); }
}

public sealed class CatalogProbeDriver : MonoBehaviour { }
