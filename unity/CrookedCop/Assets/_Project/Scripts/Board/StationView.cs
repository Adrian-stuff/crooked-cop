// One station on the board, drawn like the web board (Board.tsx): the station or interchange tile,
// the yellow exit ring, a dashed mark ring while it can be picked, the Artifact icon and the
// upper-case name. A generous invisible collider makes it easy to tap on a phone.
using CrookedCop.Core;
using TMPro;
using UnityEngine;

namespace CrookedCop.Board
{
    public class StationView : MonoBehaviour
    {
        // Where a name sits relative to its station, in board units: dx, dy (y down), alignment
        // (src/game/geometry.ts LABEL_OFFSET; dy is the text baseline).
        static (float dx, float dy, int align) LabelOffset(string side)
        {
            switch (side)
            {
                case "n": return (0, -26, 0);
                case "s": return (0, 38, 0);
                case "w": return (-26, 6, -1);
                case "ne": return (20, -22, 1);
                case "nw": return (-20, -22, -1);
                case "se": return (20, 34, 1);
                case "sw": return (-20, 34, -1);
                default: return (26, 6, 1); // e
            }
        }

        public string Id { get; private set; }

        SpriteRenderer mark, hoverFill, exitRing, artifact;
        SpriteRenderer pingRing;
        TextMeshPro artifactCount;
        bool hover, marked;
        Color markColor;
        float markIn = 1f;
        float pingUntil;
        Color pingColor;

        public void Build(BoardView board, Station s)
        {
            Id = s.Id;

            // A generous, invisible pick target, so stations are easy to tap on a phone.
            var pick = gameObject.AddComponent<SphereCollider>();
            pick.radius = 0.32f;

            BoardView.Flat(transform, "Tile", BoardView.Art(s.Interchange ? "tiles/interchange" : "tiles/station"), BoardView.OrderStation);

            exitRing = BoardView.Flat(transform, "ExitRing", BoardView.Art("tiles/exit-station"), BoardView.OrderExit);
            exitRing.gameObject.SetActive(s.Exit);

            hoverFill = BoardView.Flat(transform, "Hover", BoardView.Art("tokens/disc"), BoardView.OrderMark - 1, new Color(1, 1, 1, 0.13f));
            hoverFill.gameObject.SetActive(false);
            mark = BoardView.Flat(transform, "Mark", BoardView.Art("tokens/ring-dashed"), BoardView.OrderMark);
            mark.gameObject.SetActive(false);

            artifact = BoardView.Flat(transform, "Artifact", BoardView.Art("tiles/artifact-icon"), BoardView.OrderArtifact);
            artifact.transform.localScale = Vector3.one * (0.30f / 1.28f); // 30 board units across
            artifact.transform.localPosition = new Vector3(0, 0.002f, 0);
            artifact.gameObject.SetActive(false);
            artifactCount = board.FlatText(transform, "ArtifactCount", "", 16, Palette.Accent, BoardView.OrderArtifact + 1);
            artifactCount.alignment = TextAlignmentOptions.BaselineLeft;
            artifactCount.rectTransform.pivot = new Vector2(0f, 0.5f);
            artifactCount.transform.localPosition = new Vector3(0.14f, 0.003f, 0.10f);
            artifactCount.outlineWidth = 0.2f;
            artifactCount.outlineColor = Palette.Board;

            AddLabel(board, s);
        }

        void AddLabel(BoardView board, Station s)
        {
            var size = s.FontSize ?? (s.Major ? 24f : 15f);
            var tmp = board.FlatText(transform, "Label", s.Name.ToUpperInvariant(), size, Palette.Ink, BoardView.OrderLabel);
            tmp.fontStyle = FontStyles.Normal; // Lilita One is already heavy
            tmp.outlineWidth = 0.22f;          // the web's 5-unit board-colour stroke behind each letter
            tmp.outlineColor = Palette.Board;

            var (dx, dy, align) = LabelOffset(s.Label ?? "e");
            // The offsets were tuned for the default sizes; keep bigger text clear of the tile (StationLabels.tsx).
            var grow = size - (s.Major ? 24f : 15f);
            var side = s.Label ?? "e";
            var shiftY = side.StartsWith("s") ? grow * 0.75f : side == "e" || side == "w" ? grow * 0.35f : 0f;
            var x = dx * (s.Major ? 1.15f : 1f) + (s.LabelOffset?.X ?? 0f);
            var y = dy + shiftY + (s.LabelOffset?.Y ?? 0f);

            tmp.alignment = align < 0 ? TextAlignmentOptions.BaselineRight : align > 0 ? TextAlignmentOptions.BaselineLeft : TextAlignmentOptions.Baseline;
            tmp.rectTransform.pivot = new Vector2(align < 0 ? 1f : align > 0 ? 0f : 0.5f, 0.5f);
            tmp.transform.localPosition = new Vector3(x * BoardView.Scale, 0.004f, -y * BoardView.Scale);
            if (s.LabelAngle is float deg) tmp.transform.localRotation = Quaternion.Euler(90f, deg, 0f);
        }

        // c: the mark's colour, or null to clear. faint: the softer ring of a start pick.
        public void SetMark(Color? c, bool faint)
        {
            var was = marked;
            marked = c.HasValue;
            mark.gameObject.SetActive(marked);
            if (!marked) { hoverFill.gameObject.SetActive(false); return; }
            markColor = c.Value;
            if (faint) markColor.a = 0.55f;
            if (!was) markIn = 0f; // pop in, like the web's ring-in
            UpdateMarkLook();
        }

        public void SetExit(bool on) => exitRing.gameObject.SetActive(on);

        public void ShowPing(Color color, float seconds)
        {
            if (pingRing == null)
                pingRing = BoardView.Flat(transform, "Team ping", BoardView.Art("tokens/ring"), BoardView.OrderLabel - 1);
            pingColor = color;
            pingUntil = Time.unscaledTime + seconds;
            pingRing.gameObject.SetActive(true);
            UpdatePing();
        }

        public void ClearPing()
        {
            if (pingRing != null) pingRing.gameObject.SetActive(false);
        }

        void UpdatePing()
        {
            var left = pingUntil - Time.unscaledTime;
            if (left <= 0) { ClearPing(); return; }
            var pulse = MotionPreferences.Reduced ? 0.5f : 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f);
            pingRing.transform.localScale = Vector3.one * (1.35f + 0.4f * pulse);
            pingRing.color = new Color(pingColor.r, pingColor.g, pingColor.b, (0.6f + 0.4f * pulse) * Mathf.Min(1f, left));
        }

        public void SetArtifacts(int n)
        {
            artifact.gameObject.SetActive(n > 0);
            artifactCount.text = n > 1 ? $"×{n}" : "";
        }

        public void SetHover(bool on)
        {
            hover = on;
            if (marked) UpdateMarkLook();
        }

        // Hovering a pickable station fills its ring and makes it solid (.station.clickable:hover).
        void UpdateMarkLook()
        {
            mark.sprite = BoardView.Art(hover ? "tokens/ring" : "tokens/ring-dashed");
            mark.color = markColor;
            hoverFill.gameObject.SetActive(hover);
        }

        void Update()
        {
            if (pingRing != null && pingRing.gameObject.activeSelf) UpdatePing();
            if (!marked) return;
            if (MotionPreferences.Reduced)
            {
                markIn = 1f;
                mark.transform.localScale = Vector3.one;
                return;
            }
            // The dashed ring turns slowly (one turn per 6 s) and pops in when it appears.
            if (!hover) mark.transform.Rotate(0f, 0f, -60f * Time.deltaTime, Space.Self);
            if (markIn < 1f)
            {
                markIn = Mathf.Min(1f, markIn + Time.deltaTime / 0.25f);
                var k = 0.6f + 0.4f * (1f - Mathf.Pow(1f - markIn, 3f));
                mark.transform.localScale = Vector3.one * k;
            }
        }

        void LateUpdate()
        {
            // The exit ring breathes (.exit-ring's exit-glow).
            if (exitRing.gameObject.activeSelf)
                exitRing.color = MotionPreferences.Reduced ? Color.white : new Color(1, 1, 1, 0.75f + 0.25f * Mathf.Sin(Time.time * Mathf.PI * 2f / 2.4f));
        }
    }
}
