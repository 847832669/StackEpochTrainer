using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using CryingSnow.StackCraft;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[BepInPlugin("local.stackepoch.previewsmoke", "Life Tree Preview Smoke Test", "1.0.0")]
public sealed class CharacterPreviewProbe : BaseUnityPlugin
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private ManualLogSource log;

    private void Awake()
    {
        PlatformApi.SetApi(new NoSavePlatform());
        SceneManager.sceneLoaded += Attach;
    }

    private void Attach(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= Attach;
        var host = new GameObject("LifeTreePreviewProbe");
        DontDestroyOnLoad(host);
        var probe = host.AddComponent<CharacterPreviewProbe>();
        SceneManager.sceneLoaded -= probe.Attach;
        probe.log = Logger;
        SceneManager.sceneLoaded += probe.Loaded;
    }

    private void Loaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "Title") return;
        SceneManager.sceneLoaded -= Loaded;
        StartCoroutine(Run());
    }

    private IEnumerator Run()
    {
        var scenario = CheckLifeTree();
        while (true)
        {
            try { if (!scenario.MoveNext()) break; }
            catch (Exception error)
            {
                log.LogError("PREVIEW SMOKE FAIL: " + error);
                Application.Quit(1);
                yield break;
            }
            yield return scenario.Current;
        }
        log.LogInfo("PREVIEW SMOKE PASS");
        Application.Quit(0);
    }

    private IEnumerator CheckLifeTree()
    {
        yield return new WaitForSecondsRealtime(3);
        GameDirector.Instance.NewGame(new GameplayPrefs(120, false), null, true);
        while (SceneManager.GetActiveScene().name != "Main") yield return null;
        yield return new WaitForSecondsRealtime(2);

        var manager = CraftingManager.Instance;
        var recipe = manager.AllRecipes.OfType<LifeTreeRecipe>().Single();
        var editor = UnityEngine.Object.FindFirstObjectByType<CharacterEditorUI>(FindObjectsInactive.Include);
        var renderer = editor.GetComponent<CharacterEditorPreviewRenderer>();
        var camera = Read<Camera>(renderer, "previewCamera");
        var image = Read<RawImage>(renderer, "previewImage");
        var encyclopedia = UnityEngine.Object.FindFirstObjectByType<CardEncyclopediaPreviewRenderer>(FindObjectsInactive.Include);
        var encyclopediaUI = encyclopedia.GetComponent<CardEncyclopediaUI>();
        var encyclopediaCamera = Read<Camera>(encyclopedia, "previewCamera");
        encyclopediaUI.Open();
        encyclopedia.ShowCard(recipe.RequiredIngredients[0].card);
        var encyclopediaPosition = encyclopediaCamera.transform.position;
        var pauseLocks = Read<int>(TimeManager.Instance, "externalPauseLocks");

        FindOrCreateTask(manager, recipe).Complete();
        yield return new WaitForSecondsRealtime(0.5f);
        yield return new WaitForEndOfFrame();
        Check(Read<CraftingTask>(manager, "currentLifeTreeCraft") != null && editor.isActiveAndEnabled && Time.timeScale == 0f,
            "the native life tree recipe opened the editor while the board was paused");
        var editorPosition = camera.transform.position;
        var editorPixels = ReadPixels(camera.targetTexture);
        Check(editorPixels.Count(pixel => pixel.a > 128) > 1000, "the editor camera drew opaque card pixels");
        Check(encyclopediaCamera.transform.position == encyclopediaPosition && encyclopediaCamera.targetTexture.IsCreated(),
            "the encyclopedia preview camera and target remained in use");
        encyclopediaUI.Close();
        yield return new WaitForEndOfFrame();
        Check(editorPixels.SequenceEqual(ReadPixels(camera.targetTexture)), "closing the encyclopedia did not change a pixel in the portrait");

        var target = camera.targetTexture;
        target.Release();
        camera.targetTexture = null;
        camera.enabled = false;
        image.texture = null;
        yield return new WaitForSecondsRealtime(0.5f);
        yield return new WaitForEndOfFrame();
        Check(camera.targetTexture == target && image.texture == target && target.IsCreated() && camera.enabled &&
            editorPixels.SequenceEqual(ReadPixels(target)), "lost preview texture and bindings were restored while paused");

        var previousGender = editor.CurrentVisualData.gender;
        var newGender = previousGender == CharacterGender.Male ? CharacterGender.Female : CharacterGender.Male;
        editor.GetComponentInChildren<CharacterGenderSelector>().SelectGender(newGender, true);
        yield return new WaitForEndOfFrame();
        Check(editor.CurrentVisualData.gender == newGender && !editorPixels.SequenceEqual(ReadPixels(camera.targetTexture)),
            "changing appearance updated the preview");
        var selected = editor.CurrentVisualData.Clone();
        editor.Confirm();
        yield return null;
        var created = CardManager.Instance.AllCards.Single(card => card.Definition.name == "Card_juese1");
        Check(created.CharacterVisual.VisualData.gender == selected.gender, "confirming created the selected character");
        Check(!editor.isActiveAndEnabled && !camera.enabled, "confirming closed the editor and stopped its camera");
        Check(Read<int>(TimeManager.Instance, "externalPauseLocks") == pauseLocks, "confirming released the life tree pause lock");

        FindOrCreateTask(manager, recipe).Complete();
        yield return new WaitForSecondsRealtime(0.5f);
        yield return new WaitForEndOfFrame();
        Check(editor.isActiveAndEnabled && camera.enabled && camera.transform.position == editorPosition && image.texture == camera.targetTexture &&
            ReadPixels(camera.targetTexture).Count(pixel => pixel.a > 128) > 1000, "reopening the editor rendered in the same isolated location");
    }

    private static CraftingTask FindOrCreateTask(CraftingManager manager, LifeTreeRecipe recipe)
    {
        var existing = Read<List<CraftingTask>>(manager, "activeCraftingTasks").FirstOrDefault(task => task.Recipe == recipe);
        if (existing != null) return existing;

        CardStack stack = null;
        foreach (var ingredient in recipe.RequiredIngredients)
        {
            for (int i = 0; i < ingredient.count; i++)
            {
                var card = CardManager.Instance.CreateCardInstance(ingredient.card, new Vector3(30, 0, 30), CardStack.RefuseAll);
                if (stack == null) stack = card.Stack;
                else { card.Stack.RemoveCard(card); stack.AddCard(card); }
            }
        }
        manager.RestoreCraftingTask(stack, recipe.Id, 0f);
        return manager.GetCraftingTask(stack);
    }

    private static Color32[] ReadPixels(RenderTexture target)
    {
        var previous = RenderTexture.active;
        var texture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
        try
        {
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
            return texture.GetPixels32();
        }
        finally
        {
            RenderTexture.active = previous;
            Destroy(texture);
        }
    }

    private static T Read<T>(object instance, string field) { return (T)instance.GetType().GetField(field, Private).GetValue(instance); }

    private void Check(bool passed, string description)
    {
        if (!passed) throw new InvalidOperationException(description);
        log.LogInfo("PASS " + description);
    }

    private sealed class NoSavePlatform : IPlatformApi
    {
        public void Init() { }
        public string GetStorageRootPath() { return Path.Combine(Application.dataPath, "preview-probe-empty-data"); }
        public bool Save(string name, string data) { return true; }
        public string Load(string name, string fallback) { return fallback; }
        public bool SaveBytes(string name, byte[] data) { return true; }
        public byte[] LoadBytes(string name) { return null; }
        public bool Exists(string name) { return false; }
        public bool Delete(string name) { return true; }
        public void QuitGame() { Application.Quit(); }
        public bool InitSteam() { return false; }
        public bool IsSteamReady() { return false; }
        public void RunSteamCallbacks() { }
        public void ShutdownSteam() { }
        public bool UnlockAchievement(string id) { return false; }
        public bool HasAchievement(string id) { return false; }
    }
}
