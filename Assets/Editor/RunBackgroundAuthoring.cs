using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace CardCards.EditorTools
{
    /// <summary>Imports the supplied forest image and replaces only the Canvas background.</summary>
    public static class RunBackgroundAuthoring
    {
        public const string BackgroundPath = "Assets/Art/Backgrounds/ForestBackground.png";

        // The caller owns scene opening, Undo boundaries and saving. Existing book/card layout is retained.
        public static Image ApplyBackground(Canvas canvas)
        {
            if (canvas == null) throw new ArgumentNullException(nameof(canvas));
            AssetDatabase.ImportAsset(BackgroundPath, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter importer = AssetImporter.GetAtPath(BackgroundPath) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Background texture is missing: " + BackgroundPath);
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
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BackgroundPath);
            if (sprite == null) throw new InvalidOperationException("Background did not import as a Sprite.");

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
            image.sprite = sprite;
            image.type = Image.Type.Simple;
            image.color = Color.white;
            image.preserveAspect = true;
            image.raycastTarget = false;
            rect.SetAsFirstSibling();
            EditorUtility.SetDirty(image);
            return image;
        }
    }
}
