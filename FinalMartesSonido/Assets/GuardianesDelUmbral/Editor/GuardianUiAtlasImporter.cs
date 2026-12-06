using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace GuardianesDelUmbral.Editor
{
    /// <summary>Import the editable Canva sheet consistently on every checkout.</summary>
    public sealed class GuardianUiAtlasImporter : AssetPostprocessor
    {
        const string AtlasPath = "Assets/GuardianesDelUmbral/Resources/GuardianUI/GuardianUiAtlas.png";

        void OnPreprocessTexture()
        {
            if (assetPath != AtlasPath) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = 100;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.sRGBTexture = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.maxTextureSize = 2048;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.crunchedCompression = false;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
#pragma warning disable 0618
            importer.spritesheet = new[]
            {
                Slice("Panel", 204.8f, 128, 1638.4f, 892.9f),
                Slice("ButtonOutline", 128, 1157, 768, 149.8f),
                Slice("ButtonFilled", 1152, 1134, 768, 195.8f),
                Slice("Medallion", 128, 1440, 320, 320),
                Slice("Ember", 640, 1440, 182.4f, 320),
                Slice("Branch", 1088, 1440, 182.4f, 320),
                Slice("Lantern", 1600, 1440, 161.6f, 320),
                Slice("Divider", 204.8f, 1820, 1638.4f, 163.8f)
            };
#pragma warning restore 0618
        }

        static SpriteMetaData Slice(string name, float x, float top, float width, float height)
        {
            return new SpriteMetaData
            {
                name = name,
                rect = new Rect(x, 2048 - top - height, width, height),
                alignment = (int)SpriteAlignment.Center,
                pivot = new Vector2(.5f, .5f)
            };
        }

        [MenuItem("Guardianes/UI/Verificar recursos de interfaz")]
        public static void VerifyResources()
        {
            var texture = Resources.Load<Texture2D>("GuardianUI/GuardianUiAtlas");
            if (!texture || texture.width != 2048 || texture.height != 2048)
                throw new InvalidOperationException("El atlas de UI debe medir 2048 x 2048.");
            foreach (string name in new[] { "PlayfairDisplay-Regular", "PlayfairDisplay-SemiBold", "LobsterTwo-Regular" })
                if (!Resources.Load<Font>("GuardianUI/Fonts/" + name))
                    throw new InvalidOperationException("Falta la fuente de UI: " + name);
            int count = 0;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(AtlasPath))
                if (asset is Sprite) count++;
            if (count != 8) throw new InvalidOperationException("Se esperaban ocho sprites del atlas; encontrados: " + count);
            string report = "PASS: atlas RGBA 2048 x 2048, ocho sprites y tres fuentes cargadas.\n" +
                "Memoria: no se modifican escenas, GuardianEchoTrial ni sus textos.\n";
            Directory.CreateDirectory("CodexBackups");
            File.WriteAllText("CodexBackups/GuardianUiResources-PASS.txt", report);
            Debug.Log(report);
        }
    }
}
