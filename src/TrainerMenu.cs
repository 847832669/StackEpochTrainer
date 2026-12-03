using System;
using System.Globalization;
using CryingSnow.StackCraft;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StackEpochTrainer
{
    public sealed partial class Trainer
    {
        private const float PanelWidth = 392f;
        private const float PanelHeight = 408f;
        private const int PanelDepth = -40;
        private static readonly Color PanelBackground = new Color32(24, 30, 38, 255);
        private static readonly Color PanelBorder = new Color32(75, 88, 103, 255);
        private static readonly Color Accent = new Color32(111, 221, 177, 255);
        private static readonly Color Muted = new Color32(176, 189, 203, 255);
        private static readonly Color ErrorText = new Color32(255, 166, 146, 255);

        private bool menuOpen;
        private bool menuStartup;
        private string menuAttack, menuChance, menuDamage;
        private string menuMessage;
        private bool menuError;
        private InputManager menuInputOwner;
        private Font menuFont;
        private GUIStyle menuButton, menuField, menuLabel, menuTitle, menuHint;

        private static bool IsMenuScene()
        {
            string scene = SceneManager.GetActiveScene().name;
            return scene == "Title" || scene == "Main" || scene == "GoblinNest";
        }

        private float MenuScale()
        {
            float preferred = Mathf.Clamp(Screen.height / 900f, 0.8f, 1.4f);
            return Mathf.Min(preferred, Mathf.Min(Screen.width / (recipeTab ? 788f : 428f), Screen.height / (recipeTab ? RecipePanelHeight + 134f : 540f)));
        }

        private static Rect LauncherRect(float scale)
        {
            return new Rect(Screen.width / scale - 142, 76, 124, 34);
        }

        private Rect MenuRect(Rect launcher)
        {
            float width = recipeTab ? RecipePanelWidth : PanelWidth;
            return new Rect(launcher.xMax - width, launcher.yMax + 8, width, recipeTab ? RecipePanelHeight : PanelHeight);
        }

        private void UpdateMenuInput()
        {
            bool gameplayMenuAvailable = IsMenuScene();
            if (!gameplayMenuAvailable || !Application.isFocused || Screen.height <= 0 || Screen.width <= 0)
            {
                ReleaseMenuInput();
                if (!gameplayMenuAvailable) menuOpen = false;
                return;
            }

            float scale = MenuScale();
            Rect launcher = LauncherRect(scale);
            Vector3 mouse = Input.mousePosition;
            Vector2 position = new Vector2(mouse.x / scale, (Screen.height - mouse.y) / scale);
            bool pointerOverMenu = launcher.Contains(position) || (menuOpen && MenuRect(launcher).Contains(position));
            InputManager owner = pointerOverMenu ? InputManager.Instance : null;
            if (menuInputOwner != owner) ReleaseMenuInput();
            if (owner != null)
            {
                owner.AddLock(this);
                menuInputOwner = owner;
            }
        }

        private void ReleaseMenuInput()
        {
            if (menuInputOwner != null) menuInputOwner.RemoveLock(this);
            menuInputOwner = null;
        }

        private void LoadMenuFields()
        {
            menuAttack = currentAttack.ToString("R", CultureInfo.InvariantCulture);
            menuChance = currentChance.ToString(CultureInfo.InvariantCulture);
            menuDamage = currentDamage.ToString(CultureInfo.InvariantCulture);
            menuStartup = startEnabled.Value;
            menuError = false;
            menuMessage = null;
        }

        private void ApplyMenuFields()
        {
            float attack;
            int chance, damage;
            if (!float.TryParse(menuAttack.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out attack) || !(attack >= 0f && attack <= 100f))
            {
                SetMenuError("攻击倍率须为 0 到 100。");
                return;
            }
            if (!int.TryParse(menuChance, NumberStyles.Integer, CultureInfo.InvariantCulture, out chance) || chance < -1 || chance > 100)
            {
                SetMenuError("暴击率须为 -1 或 0 到 100。");
                return;
            }
            if (!int.TryParse(menuDamage, NumberStyles.Integer, CultureInfo.InvariantCulture, out damage) || damage < -1 || damage > 1000)
            {
                SetMenuError("暴击伤害须为 -1 或 0 到 1000。");
                return;
            }

            bool saveOnSet = Config.SaveOnConfigSet;
            float oldAttack = attackMultiplier.Value;
            int oldChance = critChance.Value, oldDamage = critDamage.Value;
            bool oldStartup = startEnabled.Value;
            Config.SaveOnConfigSet = false;
            try
            {
                attackMultiplier.Value = attack;
                critChance.Value = chance;
                critDamage.Value = damage;
                startEnabled.Value = menuStartup;
                Config.Save();
                ApplyConfig();
                refreshCards = true;
                LoadMenuFields();
                menuMessage = enabledInSession ? "已应用并保存" : "已保存。开启修改器后生效。";
                Logger.LogInfo("Combat settings saved | " + Status());
            }
            catch (Exception error)
            {
                attackMultiplier.Value = oldAttack;
                critChance.Value = oldChance;
                critDamage.Value = oldDamage;
                startEnabled.Value = oldStartup;
                SetMenuError("保存失败，请查看 BepInEx 日志。");
                Logger.LogWarning(error);
            }
            finally
            {
                Config.SaveOnConfigSet = saveOnSet;
            }
        }

        private void SetMenuError(string text)
        {
            menuError = true;
            menuMessage = text;
        }

        internal void DrawRuntimeUI()
        {
            if (!IsMenuScene() || Screen.height <= 0 || Screen.width <= 0) return;
            EnsureMenuStyles();
            float scale = MenuScale();
            Matrix4x4 originalMatrix = GUI.matrix;
            int originalDepth = GUI.depth;
            try
            {
                GUI.matrix = originalMatrix * Matrix4x4.Scale(new Vector3(scale, scale, 1));
                GUI.depth = PanelDepth;
                Rect launcher = LauncherRect(scale);
                if (GUI.Button(launcher, enabledInSession ? "修改器 · 开" : "修改器 · 关", menuButton))
                {
                    menuOpen = !menuOpen;
                    GUI.FocusControl(null);
                    if (menuOpen) LoadMenuFields();
                }

                if (menuOpen)
                {
                    Rect panel = MenuRect(launcher);
                    DrawPanel(panel);
                    Event current = Event.current;
                    if (panel.Contains(current.mousePosition) && current.type == EventType.ScrollWheel)
                        current.Use();
                }
                else if (notice != null && Time.realtimeSinceStartup < noticeUntil)
                {
                    GUI.Box(new Rect(18, 18, Mathf.Min(Screen.width / scale - 36, 560), 30), notice);
                }
            }
            finally
            {
                GUI.depth = originalDepth;
                GUI.matrix = originalMatrix;
            }
        }

        private void EnsureMenuStyles()
        {
            if (menuButton != null) return;
            menuFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial" }, 16);
            if (menuFont != null) menuFont.hideFlags = HideFlags.HideAndDontSave;
            menuButton = MakeStyle(GUI.skin.button, 15);
            menuField = MakeStyle(GUI.skin.textField, 16);
            menuField.alignment = TextAnchor.MiddleLeft;
            menuLabel = MakeStyle(GUI.skin.label, 16);
            menuLabel.alignment = TextAnchor.MiddleLeft;
            menuTitle = MakeStyle(GUI.skin.label, 20);
            menuTitle.fontStyle = FontStyle.Bold;
            menuTitle.alignment = TextAnchor.MiddleLeft;
            menuHint = MakeStyle(GUI.skin.label, 13);
            menuHint.alignment = TextAnchor.MiddleLeft;
            menuHint.normal.textColor = Muted;
        }

        private GUIStyle MakeStyle(GUIStyle source, int size)
        {
            return new GUIStyle(source) { font = menuFont, fontSize = size };
        }

        private void DrawPanel(Rect panel)
        {
            Fill(panel, PanelBorder);
            Fill(new Rect(panel.x + 1, panel.y + 1, panel.width - 2, panel.height - 2), PanelBackground);
            Fill(new Rect(panel.x + 1, panel.y + 1, panel.width - 2, 3), Accent);
            bool drawRecipes = recipeTab;
            GUI.BeginGroup(panel);
            try
            {
                GUI.Label(new Rect(18, 10, 210, 34), drawRecipes ? "灵光百科" : "战斗修改器", menuTitle);
                if (GUI.Button(new Rect(panel.width - 43, 13, 25, 30), "×", menuButton))
                {
                    menuOpen = false;
                    GUI.FocusControl(null);
                }
                if (!drawRecipes && GUI.Button(new Rect(237, 13, 100, 30), enabledInSession ? "运行中 · 关闭" : "已关闭 · 开启", menuButton))
                {
                    SetSessionEnabled(!enabledInSession);
                    menuMessage = null;
                }

                if (GUI.Button(new Rect(18, 54, 105, 29), "战斗设置", drawRecipes ? menuButton : ActiveTabStyle()))
                    SetRecipeTab(false);
                if (GUI.Button(new Rect(131, 54, 105, 29), "灵光百科", drawRecipes ? ActiveTabStyle() : menuButton))
                    SetRecipeTab(true);
                Fill(new Rect(18, 92, panel.width - 36, 1), PanelBorder);
                if (drawRecipes) DrawRecipes();
                else DrawCombatSettings();
            }
            finally
            {
                GUI.EndGroup();
            }
        }

        private void DrawCombatSettings()
        {
            menuAttack = DrawField(107, "攻击倍率", menuAttack, "0–100 倍");
            menuChance = DrawField(151, "暴击率", menuChance, "-1 或 0–100%");
            menuDamage = DrawField(195, "暴击伤害", menuDamage, "-1 或 0–1000%");
            GUI.Label(new Rect(18, 234, 356, 23), "-1 沿用原值，暴伤 150% 表示 1.5 倍。", menuHint);
            menuStartup = GUI.Toggle(new Rect(18, 267, 185, 32), menuStartup, "启动时自动启用", MakeToggleStyle());
            if (GUI.Button(new Rect(245, 267, 129, 32), "应用并保存", menuButton))
                ApplyMenuFields();

            Fill(new Rect(18, 313, 356, 1), PanelBorder);
            bool canHeal = CanHealPlayers(CardManager.Instance);
            bool guiEnabled = GUI.enabled;
            GUI.enabled = guiEnabled && canHeal;
            try
            {
                if (GUI.Button(new Rect(18, 326, 129, 32), "一键加血", menuButton))
                {
                    healQueued = true;
                    GUI.FocusControl(null);
                }
            }
            finally { GUI.enabled = guiEnabled; }
            GUI.Label(new Rect(158, 326, 216, 32), canHeal ? "恢复存活己方单位至满血" : "进入存档后可用", menuHint);
            if (menuMessage != null)
            {
                menuHint.normal.textColor = menuError ? ErrorText : Accent;
                GUI.Label(new Rect(18, 372, 356, 22), menuMessage, menuHint);
                menuHint.normal.textColor = Muted;
            }
        }

        private GUIStyle activeTabStyle;
        private GUIStyle ActiveTabStyle()
        {
            if (activeTabStyle == null)
            {
                activeTabStyle = new GUIStyle(menuButton) { fontStyle = FontStyle.Bold };
                activeTabStyle.normal.textColor = Accent;
            }
            return activeTabStyle;
        }

        private GUIStyle menuToggle;
        private GUIStyle MakeToggleStyle()
        {
            if (menuToggle == null) menuToggle = MakeStyle(GUI.skin.toggle, 15);
            return menuToggle;
        }

        private string DrawField(float y, string title, string value, string range)
        {
            GUI.Label(new Rect(18, y, 115, 31), title, menuLabel);
            string next = GUI.TextField(new Rect(137, y, 98, 31), value, 9, menuField);
            GUI.Label(new Rect(245, y, 129, 31), range, menuHint);
            return next;
        }

        private static void Fill(Rect rect, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color original = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = original;
        }
    }
}
