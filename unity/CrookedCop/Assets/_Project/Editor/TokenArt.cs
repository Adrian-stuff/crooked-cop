// Draws the web client's vector board pieces as white PNGs, tinted in the game by SpriteRenderer colour:
// the officer shield and Heister diamond from src/components/Token.tsx, the dashed mark rings, the
// name-tag pill and a plain disc. Run once from the menu (Crooked Cop > Generate Token Art);
// the PNGs are committed, so this only needs running again after changing a shape.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace CrookedCop.EditorTools
{
    public static class TokenArt
    {
        const string Dir = "Assets/_Project/Resources/Board/tokens";
        const int PxPerUnit = 4; // the importer reads these at 400 px per world unit = 4 px per board unit

        [MenuItem("Crooked Cop/Generate Token Art")]
        public static string Generate()
        {
            Directory.CreateDirectory(Dir);

            // SVG coordinates (y down), board units, from Token.tsx.
            var shield = new List<Vector2> { new Vector2(0, -31), new Vector2(25, -22), new Vector2(25, 1) };
            AddCubic(shield, new Vector2(25, 1), new Vector2(25, 17), new Vector2(13, 26), new Vector2(0, 32));
            AddCubic(shield, new Vector2(0, 32), new Vector2(-13, 26), new Vector2(-25, 17), new Vector2(-25, 1));
            shield.Add(new Vector2(-25, -22));
            var diamond = new List<Vector2> { new Vector2(0, -33), new Vector2(33, 0), new Vector2(0, 33), new Vector2(-33, 0) };
            var crest = new List<Vector2> { new Vector2(-18, -17), new Vector2(0, -24), new Vector2(18, -17) };

            const float half = 42f; // canvas half-size in board units: shapes plus the 6-unit frame
            Shape("shield-fill", half, (x, y) => Fill(shield, x, y));
            Shape("shield-frame", half, (x, y) => Stroke(Dist(shield, x, y, true), 6f));
            Shape("shield-edge", half, (x, y) => Stroke(Dist(shield, x, y, true), 1.75f));
            Shape("shield-crest", half, (x, y) => Stroke(Dist(crest, x, y, false), 1.5f));
            Shape("diamond-fill", half, (x, y) => Fill(diamond, x, y));
            Shape("diamond-frame", half, (x, y) => Stroke(Dist(diamond, x, y, true), 6f));
            Shape("diamond-edge", half, (x, y) => Stroke(Dist(diamond, x, y, true), 1.75f));

            // Rings drawn at radius 31, 6 wide (.mark-ring); dashed 8 on / 6 off along the circle.
            Shape("ring", 36f, (x, y) => Stroke(Mathf.Abs(Mathf.Sqrt(x * x + y * y) - 31f), 3f));
            Shape("ring-dashed", 36f, (x, y) =>
            {
                var r = Mathf.Sqrt(x * x + y * y);
                var along = (Mathf.Atan2(y, x) + Mathf.PI) * 31f % 14f; // dash + gap = 14 units
                var dash = Mathf.Min(along, 8f - along);                // distance inside the 8-unit dash
                return Mathf.Min(Stroke(Mathf.Abs(r - 31f), 3f), Mathf.Clamp01(dash * PxPerUnit + 0.5f));
            });
            Shape("disc", 33f, (x, y) => Mathf.Clamp01((31f - Mathf.Sqrt(x * x + y * y)) * PxPerUnit + 0.5f));

            // The name-tag pill: 60 x 30 units, fully round ends, 9-sliced by the importer.
            Shape("pill", 30f, 15f, (x, y) =>
            {
                var dx = Mathf.Max(Mathf.Abs(x) - 15f, 0f);
                return Mathf.Clamp01((15f - Mathf.Sqrt(dx * dx + y * y)) * PxPerUnit + 0.5f);
            });

            AssetDatabase.Refresh();
            return "Wrote token art to " + Dir;
        }

        // ---------- Drawing ----------

        static void Shape(string name, float half, Func<float, float, float> alpha) => Shape(name, half, half, alpha);

        static void Shape(string name, float halfW, float halfH, Func<float, float, float> alpha)
        {
            int w = Mathf.RoundToInt(halfW * 2 * PxPerUnit), h = Mathf.RoundToInt(halfH * 2 * PxPerUnit);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            for (var row = 0; row < h; row++)
            for (var col = 0; col < w; col++)
            {
                // Pixel centre in SVG units (y down); texture rows count up from the bottom.
                var x = (col + 0.5f) / PxPerUnit - halfW;
                var y = halfH - (row + 0.5f) / PxPerUnit;
                px[row * w + col] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha(x, y)) * 255));
            }
            tex.SetPixels32(px);
            File.WriteAllBytes($"{Dir}/{name}.png", tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        // Coverage of a band of half-width `halfWidth` around a curve, anti-aliased over one pixel.
        static float Stroke(float distance, float halfWidth) => Mathf.Clamp01((halfWidth - distance) * PxPerUnit + 0.5f);

        static float Fill(List<Vector2> poly, float x, float y)
        {
            var d = Dist(poly, x, y, true);
            return Mathf.Clamp01((Inside(poly, x, y) ? d : -d) * PxPerUnit + 0.5f);
        }

        static void AddCubic(List<Vector2> pts, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            for (var i = 1; i <= 24; i++)
            {
                var t = i / 24f;
                var u = 1 - t;
                pts.Add(u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d);
            }
        }

        static bool Inside(List<Vector2> poly, float x, float y)
        {
            var inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                var a = poly[i]; var b = poly[j];
                if ((a.y > y) != (b.y > y) && x < (b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        static float Dist(List<Vector2> pts, float x, float y, bool closed)
        {
            var p = new Vector2(x, y);
            var best = float.MaxValue;
            var n = closed ? pts.Count : pts.Count - 1;
            for (var i = 0; i < n; i++)
            {
                var a = pts[i]; var b = pts[(i + 1) % pts.Count];
                var ab = b - a;
                var t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
            }
            return best;
        }
    }
}
