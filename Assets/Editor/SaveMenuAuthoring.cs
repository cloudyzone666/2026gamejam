using System;
using System.IO;
using CardCards.Run;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace CardCards.EditorTools
{
    /// <summary>Adds only the save interface and its RunController reference to the existing scene.</summary>
    public static class SaveMenuAuthoring
    {
        private const string ScenePath = "Assets/Scenes/SampleScene.unity";
        private static readonly Color Paper = new Color(.93f, .91f, .79f, 1f);
        private static readonly Color Backing = new Color(.025f, .105f, .09f, 1f);
        private static readonly Color ButtonColor = new Color(.25f, .39f, .30f, 1f);

        [MenuItem("Card Cards/Authoring/Apply Save Menu")]
        public static void Apply()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            RunController owner = UnityEngine.Object.FindObjectOfType<RunController>(true);
            if (owner == null) throw new InvalidOperationException("Existing RunController is required.");
            Canvas canvas = owner.BattleView != null ? owner.BattleView.GetComponentInParent<Canvas>() : null;
            if (canvas == null) canvas = UnityEngine.Object.FindObjectOfType<Canvas>(true);
            if (canvas == null) throw new InvalidOperationException("Existing Canvas is required.");

            RectTransform root = FullRect("SaveInterface", canvas.transform);
            SaveMenuView view = GetOrAdd<SaveMenuView>(root.gameObject);
            RectTransform title = Panel("TitlePanel", root, Backing);
            TextAt("Title", title, "林间远征", 640, 120, 800, 70, 46);
            TextAt("Subtitle", title, "冒险进度自动保存", 640, 185, 800, 40, 20);
            Text titleSummary = TextAt("Summary", title, "尚无冒险存档", 640, 275, 820, 115, 22);
            Button continueRun = ButtonAt("ContinueRun", title, "继续冒险", 640, 395, 310, 52);
            Button newRun = ButtonAt("NewRun", title, "开始新冒险", 640, 463, 310, 52);
            Button quitGame = ButtonAt("QuitGame", title, "退出游戏", 640, 531, 310, 52);
            Text titleMessage = TextAt("Message", title, "", 640, 628, 940, 82, 18);

            RectTransform pause = Panel("PausePanel", root, new Color(Backing.r, Backing.g, Backing.b, .97f));
            TextAt("Title", pause, "游戏暂停", 640, 125, 800, 64, 36);
            Text pauseSummary = TextAt("Summary", pause, "", 640, 235, 900, 100, 21);
            TextAt("Hints", pause, "战斗中退出：继续冒险时返回本场战前整备。\n地图、整备与奖励：保留已完成的操作。", 640, 322, 900, 68, 18);
            Button resume = ButtonAt("ResumeGame", pause, "继续游戏", 640, 408, 340, 52);
            Button returnToTitle = ButtonAt("SaveAndReturn", pause, "保存并返回主菜单", 640, 474, 340, 52);
            Button quit = ButtonAt("SaveAndQuit", pause, "保存并退出游戏", 640, 540, 340, 52);
            Text pauseMessage = TextAt("Message", pause, "", 640, 635, 980, 80, 18);

            Text status = TextAt("SaveStatus", root, "", 450, 22, 300, 36, 15);
            status.alignment = TextAnchor.MiddleLeft;
            Button retry = ButtonAt("RetrySave", root, "重试保存", 1000, 22, 150, 34, 16);
            Button openPause = ButtonAt("PauseButton", root, "菜单  Esc", 200, 20, 130, 34, 16);

            RectTransform confirmation = Panel("ConfirmationPanel", root, new Color(Backing.r, Backing.g, Backing.b, .99f));
            Text confirmText = TextAt("ConfirmText", confirmation, "开始新冒险？", 640, 310, 900, 210, 26);
            Button confirm = ButtonAt("ConfirmNewRun", confirmation, "确认开始", 470, 500, 260, 54);
            Button cancel = ButtonAt("CancelNewRun", confirmation, "取消", 810, 500, 260, 54);

            Bind(view, "titlePanel", title.gameObject); Bind(view, "titleSummary", titleSummary); Bind(view, "titleMessage", titleMessage);
            Bind(view, "continueRun", continueRun); Bind(view, "newRun", newRun); Bind(view, "quitGame", quitGame);
            Bind(view, "pausePanel", pause.gameObject); Bind(view, "pauseSummary", pauseSummary); Bind(view, "pauseMessage", pauseMessage);
            Bind(view, "resumeGame", resume); Bind(view, "saveAndReturn", returnToTitle); Bind(view, "saveAndQuit", quit);
            Bind(view, "pauseButton", openPause); Bind(view, "saveStatus", status); Bind(view, "retrySave", retry);
            Bind(view, "confirmationPanel", confirmation.gameObject); Bind(view, "confirmationText", confirmText);
            Bind(view, "confirmNewRun", confirm); Bind(view, "cancelNewRun", cancel); Bind(owner, "saveMenu", view);
            title.gameObject.SetActive(true);
            pause.gameObject.SetActive(false);
            confirmation.gameObject.SetActive(false);
            retry.gameObject.SetActive(false);
            openPause.gameObject.SetActive(false);
            root.SetAsLastSibling();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save save-menu scene wiring.");
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/SaveMenu-authoring.json", "{\"success\":true,\"scene\":\"" + ScenePath + "\",\"root\":\"Canvas/SaveInterface\"}");
            Debug.Log("Save menu added to the existing scene without rebuilding battle or run content.");
        }

        private static T GetOrAdd<T>(GameObject target) where T : Component
        {
            T component = target.GetComponent<T>();
            return component != null ? component : target.AddComponent<T>();
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            Transform existing = parent.Find(name);
            RectTransform rect = existing != null ? existing as RectTransform : new GameObject(name, typeof(RectTransform)).transform as RectTransform;
            if (rect == null) throw new InvalidOperationException("Expected UI rectangle: " + name);
            rect.SetParent(parent, false);
            rect.gameObject.layer = 5;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            return rect;
        }

        private static RectTransform FullRect(string name, Transform parent)
        {
            RectTransform rect = Rect(name, parent);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.pivot = new Vector2(.5f, .5f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static RectTransform RectAt(string name, Transform parent, float x, float y, float width, float height)
        {
            RectTransform rect = Rect(name, parent);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private static RectTransform Panel(string name, Transform parent, Color color)
        {
            RectTransform rect = FullRect(name, parent);
            Image image = GetOrAdd<Image>(rect.gameObject);
            image.color = color; image.raycastTarget = true;
            return rect;
        }

        private static Text TextAt(string name, Transform parent, string value, float x, float y, float width, float height, int size)
        {
            Text label = GetOrAdd<Text>(RectAt(name, parent, x, y, width, height).gameObject);
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.text = value; label.fontSize = size; label.color = Paper;
            label.alignment = TextAnchor.MiddleCenter; label.raycastTarget = false; label.supportRichText = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
            return label;
        }

        private static Button ButtonAt(string name, Transform parent, string value, float x, float y, float width, float height, int size = 21)
        {
            RectTransform rect = RectAt(name, parent, x, y, width, height);
            Image image = GetOrAdd<Image>(rect.gameObject);
            image.color = ButtonColor; image.raycastTarget = true;
            Button button = GetOrAdd<Button>(rect.gameObject);
            button.targetGraphic = image; button.navigation = new Navigation { mode = Navigation.Mode.None };
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white; colors.highlightedColor = new Color(1.15f, 1.12f, .95f);
            colors.pressedColor = new Color(.7f, .8f, .7f); colors.disabledColor = new Color(.5f, .5f, .5f, .75f);
            button.colors = colors;
            TextAt("Label", rect, value, width * .5f, height * .5f, width - 16, height - 8, size);
            return button;
        }

        private static void Bind(UnityEngine.Object target, string field, UnityEngine.Object value)
        {
            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(field);
            if (property == null) throw new InvalidOperationException(target.name + " is missing field " + field);
            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
