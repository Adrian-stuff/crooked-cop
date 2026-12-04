// Import settings for the art copied from the web client (public/assets).
// Board art (Resources/Board) is drawn on the board at the web's scale: the web renders it at
// 2 px per board unit and one board unit is 0.01 world units, so 200 px per world unit.
// UI art (Art/) is used by uGUI Images.
using UnityEditor;
using UnityEngine;

namespace CrookedCop.EditorTools
{
    public class ArtImporter : AssetPostprocessor
    {
        const string BoardArt = "Assets/_Project/Resources/Board/";
        const string UiArt = "Assets/_Project/Art/";

        void OnPreprocessTexture()
        {
            var board = assetPath.StartsWith(BoardArt);
            if (!board && !assetPath.StartsWith(UiArt)) return;

            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.textureCompression = TextureImporterCompression.Uncompressed; // flat colours band when compressed
            ti.mipmapEnabled = board;                                         // the board is seen from far away
            ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
            ti.anisoLevel = board ? 8 : 1;                                      // stays sharp at a slant

            var settings = new TextureImporterSettings();
            ti.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spritePixelsPerUnit = board ? 200f : 100f;
            settings.spriteAlignment = (int)SpriteAlignment.Center;

            var file = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            // Rail pieces and their end caps grow from their left edge, as in src/components/Rails.tsx.
            if (assetPath.Contains("/rails/"))
            {
                settings.spriteAlignment = (int)SpriteAlignment.Custom;
                settings.spritePivot = new Vector2(0f, 0.5f);
            }
            // Token art is drawn at 4 px per board unit (TokenArt.cs).
            if (assetPath.Contains("/tokens/")) settings.spritePixelsPerUnit = 400f;
            ti.SetTextureSettings(settings);

            // The name-tag pill stretches sideways without bending its round ends.
            if (file == "pill") ti.spriteBorder = new Vector4(60, 60, 60, 60);
            // Rounded panels and their shadow (UiKit.cs) keep their corners when stretched.
            if (assetPath.Contains("/Art/ui/")) ti.spriteBorder = file == "shadow" ? new Vector4(50, 50, 50, 50) : new Vector4(20, 20, 20, 20);
        }
    }
}
