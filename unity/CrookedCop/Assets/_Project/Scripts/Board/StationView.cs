// One station on the board: its disc, label, pick collider, and the rings that mark it.
using CrookedCop.Core;
using TMPro;
using UnityEngine;

namespace CrookedCop.Board
{
    public class StationView : MonoBehaviour
    {
        public string Id { get; private set; }

        BoardView board;
        GameObject mark;
        GameObject exitRing;
        GameObject artifact;
        Transform disc;
        float radius;
        bool hover;

        public void Build(BoardView b, Station s, float r)
        {
            board = b;
            Id = s.Id;
            radius = r;

            disc = Prim(PrimitiveType.Cylinder, "Disc", new Vector3(r * 2, 0.05f, r * 2), new Vector3(0, 0.07f, 0), b.StationMaterial).transform;

            // A generous, invisible pick target, so stations are easy to tap on a phone.
            var pick = gameObject.AddComponent<SphereCollider>();
            pick.radius = Mathf.Max(r * 1.6f, 0.3f);
            pick.center = new Vector3(0, 0.1f, 0);

            mark = Prim(PrimitiveType.Cylinder, "Mark", new Vector3(r * 2 + 0.16f, 0.02f, r * 2 + 0.16f), new Vector3(0, 0.05f, 0), b.MarkMaterial);
            mark.SetActive(false);

            exitRing = Prim(PrimitiveType.Cylinder, "ExitRing", new Vector3(r * 2 + 0.34f, 0.015f, r * 2 + 0.34f), new Vector3(0, 0.035f, 0),
                b.Tinted(b.MarkMaterial, Palette.Accent, 1.2f));
            exitRing.SetActive(s.Exit);

            artifact = Prim(PrimitiveType.Cube, "Artifact", Vector3.one * 0.13f, new Vector3(0, 0.3f, 0), b.Tinted(b.PawnMaterial, Palette.Accent, 2.2f));
            artifact.transform.localRotation = Quaternion.Euler(45, 0, 45);
            artifact.SetActive(false);

            AddLabel(s);
        }

        GameObject Prim(PrimitiveType type, string name, Vector3 scale, Vector3 pos, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.localScale = scale;
            go.transform.localPosition = pos;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            Destroy(go.GetComponent<Collider>());
            return go;
        }

        void AddLabel(Station s)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(transform, false);
            var tmp = go.AddComponent<TextMeshPro>();
            if (board.LabelFont != null) tmp.font = board.LabelFont;
            tmp.text = s.Name;
            tmp.fontSize = (s.FontSize ?? (s.Major ? 24f : 15f)) * 0.12f;
            tmp.color = s.Major ? Palette.Ink : Palette.InkSoft;
            tmp.fontStyle = s.Major ? FontStyles.Bold : FontStyles.Normal;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.rectTransform.sizeDelta = new Vector2(4f, 0.6f);

            // Lay the text flat on the board, beside the station on the slide's label side.
            go.transform.localRotation = Quaternion.Euler(90, 0, 0);
            var d = radius + 0.12f;
            var side = s.Label ?? "e";
            var off = Vector3.zero;
            if (side.Contains("n")) off.z += d;
            if (side.Contains("s")) off.z -= d;
            if (side.Contains("e")) off.x += d;
            if (side.Contains("w")) off.x -= d;
            tmp.alignment = side.Contains("e") ? TextAlignmentOptions.Left
                : side.Contains("w") ? TextAlignmentOptions.Right : TextAlignmentOptions.Center;
            tmp.rectTransform.pivot = new Vector2(side.Contains("e") ? 0f : side.Contains("w") ? 1f : 0.5f, 0.5f);
            if (s.LabelOffset != null) off += new Vector3(s.LabelOffset.X, 0, -s.LabelOffset.Y) * BoardView.Scale;
            go.transform.localPosition = off + new Vector3(0, 0.02f, 0);
        }

        public void SetMark(Color? c)
        {
            mark.SetActive(c.HasValue);
            if (c.HasValue) mark.GetComponent<Renderer>().sharedMaterial = board.Tinted(board.MarkMaterial, c.Value, 1.4f);
        }

        public void SetExit(bool on) => exitRing.SetActive(on);
        public void SetArtifact(bool on) => artifact.SetActive(on);
        public void SetHover(bool on) => hover = on;

        void Update()
        {
            // Hovered stations lift a little; Artifacts turn slowly.
            var target = hover ? 0.11f : 0.07f;
            var p = disc.localPosition;
            p.y = Mathf.Lerp(p.y, target, Time.deltaTime * 12f);
            disc.localPosition = p;
            if (artifact.activeSelf) artifact.transform.Rotate(0, 40f * Time.deltaTime, 0, Space.World);
        }
    }
}
