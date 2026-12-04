// The board, built at runtime from Resources/map.json (the same map the web client draws) with the
// web client's art: rail pieces and caps from public/assets/board/rails, station tiles, the Artifact
// icon, and the shield / diamond tokens. Everything lies flat on the table and is drawn in a fixed
// order (sorting orders below), like the web's SVG layers. It shows a View; it never decides anything.
using System.Collections.Generic;
using System.Linq;
using CrookedCop.Core;
using TMPro;
using UnityEngine;

namespace CrookedCop.Board
{
    public class BoardView : MonoBehaviour
    {
        // World units per board unit: the 1920x1080 board becomes 19.2 x 10.8.
        public const float Scale = 0.01f;

        // Draw order, bottom to top (the web's SVG layer order).
        public const int OrderBoard = 0, OrderWatermark = 5, OrderRailGlow = 10, OrderRailCore = 20, OrderExit = 40,
            OrderMark = 45, OrderStation = 50, OrderArtifact = 60, OrderLabel = 70, OrderPawns = 100;

        // Rail art cross-section in board units (Rails.tsx): 32 tall, a 15-unit core, 16-unit caps.
        const float RailHeight = 32f, RailCore = 15f, CapWidth = 16f, Seam = 0.5f;

        [SerializeField] TMP_FontAsset labelFont;

        public MapData Map { get; private set; }
        public TMP_FontAsset LabelFont => labelFont;

        readonly Dictionary<string, StationView> stations = new Dictionary<string, StationView>();
        readonly Dictionary<string, PawnView> pawns = new Dictionary<string, PawnView>();
        Transform pawnRoot;

        public IReadOnlyDictionary<string, StationView> Stations => stations;
        public IReadOnlyDictionary<string, PawnView> Pawns => pawns;

        void Awake()
        {
            Map = MapData.Load(Resources.Load<TextAsset>("map").text);
            Build();
        }

        // Board position of a map coordinate: x to the right, z away from the viewer, y up.
        public Vector3 ToWorld(float x, float y) =>
            new Vector3((x - Map.Width / 2f) * Scale, 0f, (Map.Height / 2f - y) * Scale);

        public Vector3 StationPosition(string id)
        {
            var s = Map.StationById(id);
            return s == null ? Vector3.zero : ToWorld(s.X, s.Y);
        }

        // ---------- Art ----------

        static readonly Dictionary<string, Sprite> art = new Dictionary<string, Sprite>();
        static Sprite square;

        // A sprite from Resources/Board, e.g. "tiles/station" or "tokens/ring".
        public static Sprite Art(string path)
        {
            if (art.TryGetValue(path, out var s)) return s;
            s = Resources.Load<Sprite>("Board/" + path);
            if (s == null) Debug.LogWarning($"Missing board art: Resources/Board/{path}");
            return art[path] = s;
        }

        // A 1 x 1 world-unit white square, for the board surface and simple bars.
        public static Sprite Square => square != null ? square
            : square = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);

        // A sprite lying flat on the board, facing up, with its top edge pointing away from the viewer.
        public static SpriteRenderer Flat(Transform parent, string name, Sprite sprite, int order, Color? color = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            if (color.HasValue) sr.color = color.Value;
            return sr;
        }

        // Text lying flat on the board.
        public TextMeshPro FlatText(Transform parent, string name, string text, float boardUnits, Color color, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var tmp = go.AddComponent<TextMeshPro>();
            if (labelFont != null) tmp.font = labelFont;
            tmp.text = text;
            tmp.fontSize = boardUnits * 0.11f; // TMP world text: font size 10 is about 1 world unit per em
            tmp.color = color;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.rectTransform.sizeDelta = new Vector2(6f, 1f);
            tmp.GetComponent<MeshRenderer>().sortingOrder = order;
            return tmp;
        }

        // ---------- Building ----------

        void Build()
        {
            var w = Map.Width * Scale; var h = Map.Height * Scale;
            var surface = Flat(transform, "BoardSurface", Square, OrderBoard, Palette.Board);
            surface.transform.localScale = new Vector3(w + 1f, h + 1f, 1f);
            surface.transform.localPosition = new Vector3(0, -0.01f, 0);

            // The web board's faint logo in the middle of the map.
            var mark = Flat(transform, "Watermark", Art("logo-watermark"), OrderWatermark, new Color(1, 1, 1, 0.07f));
            mark.transform.localPosition = ToWorld(980, 540);
            mark.transform.localScale = Vector3.one * (5.8f / 2.8f);

            BuildRails();

            var stationRoot = new GameObject("Stations").transform;
            stationRoot.SetParent(transform, false);
            foreach (var s in Map.Stations)
            {
                var go = new GameObject(s.Id);
                go.transform.SetParent(stationRoot, false);
                go.transform.localPosition = ToWorld(s.X, s.Y);
                var view = go.AddComponent<StationView>();
                view.Build(this, s);
                stations[s.Id] = view;
            }

            pawnRoot = new GameObject("Pawns").transform;
            pawnRoot.SetParent(transform, false);
        }

        // Every line from the rail art: all glow first, then all cores, so a crossing line's glow
        // never covers another line's core (Rails.tsx).
        void BuildRails()
        {
            var root = new GameObject("Rails").transform;
            root.SetParent(transform, false);
            foreach (var line in Map.Lines)
            {
                var rail = Art($"rails/rail-{line.Id}");
                var cap = Art($"rails/rail-end-{line.Id}");
                if (rail == null || cap == null) continue;
                var railCore = CoreOf(rail);
                var capCore = CoreOf(cap);
                foreach (var seg in line.Segments)
                {
                    var pts = seg.Select(PointPosition).ToList();
                    for (var i = 0; i + 1 < pts.Count; i++)
                    {
                        AddPiece(root, $"{line.Id}-glow", pts[i], pts[i + 1], rail, cap, OrderRailGlow);
                        AddPiece(root, $"{line.Id}-core", pts[i], pts[i + 1], railCore, capCore, OrderRailCore);
                    }
                }
            }
        }

        // The middle band of a rail sprite: just its solid core.
        static Sprite CoreOf(Sprite s)
        {
            var r = s.rect;
            var band = r.height * RailCore / RailHeight;
            return Sprite.Create(s.texture, new Rect(r.x, r.y + (r.height - band) / 2f, r.width, band),
                new Vector2(0f, 0.5f), s.pixelsPerUnit, 0, SpriteMeshType.FullRect);
        }

        // One straight rail between two points, rounded at both ends by its caps.
        void AddPiece(Transform root, string name, Vector3 a, Vector3 b, Sprite rail, Sprite cap, int order)
        {
            var d = b - a;
            var len = d.magnitude;
            if (len < 0.0001f) return;
            var piece = new GameObject(name).transform;
            piece.SetParent(root, false);
            piece.localPosition = a;
            piece.localRotation = Quaternion.Euler(0f, -Mathf.Atan2(d.z, d.x) * Mathf.Rad2Deg, 0f);

            var body = Flat(piece, "Rail", rail, order);
            body.transform.localScale = new Vector3(len / rail.bounds.size.x, 1f, 1f);
            var end = Flat(piece, "End", cap, order);
            end.transform.localPosition = new Vector3(len - Seam * Scale, 0, 0);
            var start = Flat(piece, "Start", cap, order);
            start.transform.localPosition = new Vector3(Seam * Scale, 0, 0);
            start.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * start.transform.localRotation;
        }

        Vector3 PointPosition(LinePoint p) => p.Station != null ? StationPosition(p.Station) : ToWorld(p.X ?? 0, p.Y ?? 0);

        // ---------- Showing a View ----------

        public void ShowView(View v, Dictionary<string, int> seats)
        {
            var artifacts = v.Artifacts ?? new Dictionary<string, int>();
            foreach (var kv in stations)
            {
                kv.Value.SetExit(v.Exits != null && v.Exits.Contains(kv.Key));
                kv.Value.SetArtifacts(artifacts.TryGetValue(kv.Key, out var n) ? n : 0);
            }

            // Pawns in player order, yours last so it draws on top (Board.tsx).
            var showPawns = v.Phase != Phase.Lobby;
            var shown = showPawns
                ? v.Players.Where(p => p.Station != null && p.Role != Role.Spectator && p.Status != PlayerStatus.Escaped).ToList()
                : new List<PublicPlayer>();
            shown = shown.Where(p => p.Id != v.Me).Concat(shown.Where(p => p.Id == v.Me)).ToList();

            foreach (var id in pawns.Keys.Where(id => shown.All(p => p.Id != id)).ToList())
            {
                pawns[id].gameObject.SetActive(false);
                Destroy(pawns[id].gameObject);
                pawns.Remove(id);
            }

            var crowd = shown.GroupBy(p => p.Station).ToDictionary(g => g.Key, g => g.ToList());
            for (var order = 0; order < shown.Count; order++)
            {
                var p = shown[order];
                if (!pawns.TryGetValue(p.Id, out var pawn))
                {
                    var go = new GameObject("Pawn-" + p.Name);
                    go.transform.SetParent(pawnRoot, false);
                    pawn = go.AddComponent<PawnView>();
                    pawns[p.Id] = pawn;
                }
                var seat = seats.TryGetValue(p.Id, out var s) ? s : -1;
                pawn.Show(this, p, seat, p.Id == v.Me, v.Phase == Phase.Police && v.PoliceTurn == p.Id, OrderPawns + order * 10);

                // One pawn sits up and to the right of its station; a crowd fans out around it.
                var here = crowd[p.Station];
                var n = here.Count;
                var i = here.IndexOf(p);
                var angle = n == 1 ? -Mathf.PI / 4f : i / (float)n * Mathf.PI * 2f - Mathf.PI / 2f;
                var r = n == 1 ? 46f : Mathf.Max(54f, n * 13f);
                var st = Map.StationById(p.Station);
                pawn.MoveTo(ToWorld(st.X + Mathf.Cos(angle) * r, st.Y + Mathf.Sin(angle) * r));
            }
        }

        // Highlights: what each station is marked as for the current pick (null clears).
        public void SetMarks(IDictionary<string, Color> marks, bool faint = false)
        {
            foreach (var kv in stations)
                kv.Value.SetMark(marks != null && marks.TryGetValue(kv.Key, out var c) ? c : (Color?)null, faint);
        }

        public void SetHover(string id)
        {
            foreach (var kv in stations) kv.Value.SetHover(kv.Key == id);
        }
    }
}
