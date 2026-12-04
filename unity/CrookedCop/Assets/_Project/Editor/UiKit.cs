// The UI's building blocks, made once and committed: the TextMeshPro font assets for the web client's
// two typefaces (Lilita One for display, Inter for text, both OFL, in Assets/_Project/Fonts) and the
// rounded panel sprites (Art/ui). Run from the menu (Crooked Cop > Build UI Kit) after changing a font
// file or a panel shape; Rebuild Main Scene then picks them up.
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace CrookedCop.EditorTools
{
    public static class UiKit
    {
        const string FontDir = "Assets/_Project/Fonts";
        const string UiDir = "Assets/_Project/Art/ui";

        public const string DisplayFont = FontDir + "/LilitaOne SDF.asset";
        public const string TextFont = FontDir + "/Inter SDF.asset";

        [MenuItem("Crooked Cop/Build UI Kit")]
        public static string Build()
        {
            var display = MakeFont("LilitaOne-Regular", "LilitaOne SDF");
            var regular = MakeFont("Inter-Regular", "Inter SDF");
            var semi = MakeFont("Inter-SemiBold", "Inter SemiBold SDF");
            var bold = MakeFont("Inter-Bold", "Inter Bold SDF");

            // <b> and FontStyles.Bold use the real bold face instead of a smeared regular;
            // <font-weight=600> the semibold. Missing glyphs (♪, ◎ ...) fall back to TMP's default font.
            regular.fontWeightTable[6].regularTypeface = semi;
            regular.fontWeightTable[7].regularTypeface = bold;
            var fallback = TMP_Settings.defaultFontAsset;
            foreach (var f in new[] { display, regular, semi, bold })
            {
                if (f.fallbackFontAssetTable == null) f.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>();
                if (fallback != null && fallback != f && !f.fallbackFontAssetTable.Contains(fallback)) f.fallbackFontAssetTable.Add(fallback);
                EditorUtility.SetDirty(f);
            }

            Directory.CreateDirectory(UiDir);
            const int r = 14; // corner radius in reference pixels (the web's 10 px at its smaller scale)
            Rounded("round", 64, r, 0f);
            Rounded("round-line", 64, r, 2f);
            Rounded("round-thick", 64, r, 4f);
            Shadow("shadow", 128, 22, 18f);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return "Built fonts in " + FontDir + " and panel sprites in " + UiDir;
        }

        static TMP_FontAsset MakeFont(string file, string assetName)
        {
            var path = $"{FontDir}/{assetName}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (existing != null) return existing;

            var font = AssetDatabase.LoadAssetAtPath<Font>($"{FontDir}/{file}.ttf") ?? throw new System.Exception($"Missing {FontDir}/{file}.ttf");
            // Dynamic: glyphs are added to the atlas as they're first drawn, so any name or chat text works.
            var fa = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            fa.name = assetName;
            AssetDatabase.CreateAsset(fa, path);
            fa.atlasTextures[0].name = assetName + " Atlas";
            fa.material.name = assetName + " Material";
            AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
            AssetDatabase.AddObjectToAsset(fa.material, fa);
            // Pre-fill the printable ASCII range so the first frame of most screens has its glyphs.
            fa.TryAddCharacters(" !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~·…−×→✓●★", out _);
            EditorUtility.SetDirty(fa);
            return fa;
        }

        // A white rounded square (or its outline, `stroke` px wide), 9-sliced by ArtImporter.
        static void Rounded(string name, int size, float radius, float stroke)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            var half = size / 2f;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                // Signed distance to a rounded square filling the texture.
                var qx = Mathf.Abs(x + 0.5f - half) - (half - radius);
                var qy = Mathf.Abs(y + 0.5f - half) - (half - radius);
                var outside = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0) - radius;
                var a = Mathf.Clamp01(0.5f - outside);
                if (stroke > 0f) a = Mathf.Min(a, Mathf.Clamp01(outside + stroke + 0.5f));
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255));
            }
            Save(tex, px, name);
        }

        // A soft dark blur under floating cards (the web's box-shadow), 9-sliced.
        static void Shadow(string name, int size, float radius, float blur)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            var half = size / 2f;
            var inner = half - blur;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var qx = Mathf.Abs(x + 0.5f - half) - (inner - radius);
                var qy = Mathf.Abs(y + 0.5f - half) - (inner - radius);
                var outside = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0) - radius;
                var a = Mathf.Clamp01(1f - (outside + blur) / (2f * blur));
                a = a * a * (3f - 2f * a);
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255));
            }
            Save(tex, px, name);
        }

        static void Save(Texture2D tex, Color32[] px, string name)
        {
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes($"{UiDir}/{name}.png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
