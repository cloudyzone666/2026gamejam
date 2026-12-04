using System;
using System.IO;
using CardCards.Run;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace CardCards.EditorTools
{
    /// <summary>Imports the supplied map images and wires the existing Canvas background.</summary>
    public static class RunBackgroundAuthoring
    {
        public const string BackgroundPath = "Assets/Art/Backgrounds/ForestBackground.png";
        public const string SpringBackgroundPath = "Assets/Art/Backgrounds/汹涌暗泉.png";
        public const string LairBackgroundPath = "Assets/Art/Backgrounds/骷髅巢穴.png";

        [MenuItem("Card Cards/Authoring/Apply Map Backgrounds")]
        public static void Apply()
        {
            const string scenePath = "Assets/Scenes/SampleScene.unity";
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            RunView view = UnityEngine.Object.FindObjectOfType<RunView>(true);
            if (view == null) throw new InvalidOperationException("Existing run interface is required.");
            Canvas canvas = view.GetComponentInParent<Canvas>();
            ApplyBackground(canvas, view);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save map background wiring.");
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/MapBackground-authoring.json", "{\"success\":true,\"stages\":3,\"scene\":\"" + scenePath + "\"}");
            Debug.Log("Three map backgrounds imported and wired; map progression and restored saves select their stage.");
        }

        // The caller owns scene opening, Undo boundaries and saving. Existing book/card layout is retained.
        public static Image ApplyBackground(Canvas canvas, RunView view)
        {
            if (canvas == null) throw new ArgumentNullException(nameof(canvas));
            if (view == null) throw new ArgumentNullException(nameof(view));
            string[] paths = { BackgroundPath, SpringBackgroundPath, LairBackgroundPath };
            var sprites = new Sprite[paths.Length];
            for (int i = 0; i < paths.Length; i++) sprites[i] = ImportBackground(paths[i]);

            Transform existing = canvas.transform.Find("Background");
            Image image;
            if (existing == null)
            {
                GameObject root = new GameObject("Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                root.transform.SetParent(canvas.transform, false);
                image = root.GetComponent<Image>();
            }
            else
            {
                image = existing.GetComponent<Image>();
                if (image == null) throw new InvalidOperationException("Existing Canvas/Background must have an Image.");
            }

            RectTransform rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(.5f, .5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            image.gameObject.layer = canvas.gameObject.layer;
            image.gameObject.SetActive(true);
            image.sprite = sprites[0];
            image.type = Image.Type.Simple;
            image.color = Color.white;
            image.preserveAspect = true;
            image.raycastTarget = false;
            rect.SetAsFirstSibling();
            EditorUtility.SetDirty(image);
            var serialized = new SerializedObject(view);
            serialized.FindProperty("stageBackground").objectReferenceValue = image;
            SerializedProperty backgrounds = serialized.FindProperty("stageBackgrounds");
            SerializedProperty names = serialized.FindProperty("stageNames");
            string[] labels = { "林间歧路", "汹涌暗泉", "骷髅巢穴" };
            backgrounds.arraySize = names.arraySize = sprites.Length;
            for (int i = 0; i < sprites.Length; i++)
            {
                backgrounds.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
                names.GetArrayElementAtIndex(i).stringValue = labels[i];
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return image;
        }

        private static Sprite ImportBackground(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Background texture is missing: " + path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 100f;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.isReadable = false;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            TextureImporterSettings settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) throw new InvalidOperationException("Background did not import as a Sprite: " + path);
            return sprite;
        }
    }
}
