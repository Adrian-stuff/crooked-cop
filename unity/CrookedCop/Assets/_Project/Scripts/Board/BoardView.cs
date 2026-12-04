// The 3D board, built at runtime from Resources/map.json (the same map the web client draws),
// and the pawns on it. It shows a View; it never decides anything.
using System.Collections.Generic;
using System.Linq;
using CrookedCop.Core;
using TMPro;
using UnityEngine;

namespace CrookedCop.Board
{
    public class BoardView : MonoBehaviour
    {
        // Board units per slide pixel: the 1920x1080 slide becomes a 19.2 x 10.8 board.
        public const float Scale = 0.01f;
        const float StationRadius = 0.16f;
        const float InterchangeRadius = 0.24f;
        const float LineRadius = 0.075f;

        [SerializeField] Material boardMaterial;
        [SerializeField] Material stationMaterial;
        [SerializeField] Material lineMaterial;   // emissive; tinted per line
        [SerializeField] Material pawnMaterial;
        [SerializeField] Material markMaterial;   // emissive; tinted per mark
        [SerializeField] TMP_FontAsset labelFont;

        public MapData Map { get; private set; }

        readonly Dictionary<string, StationView> stations = new Dictionary<string, StationView>();
        readonly Dictionary<string, PawnView> pawns = new Dictionary<string, PawnView>();
        readonly Dictionary<string, Material> tinted = new Dictionary<string, Material>();
        Transform pawnRoot;

        public IReadOnlyDictionary<string, StationView> Stations => stations;
        public IReadOnlyDictionary<string, PawnView> Pawns => pawns;

        void Awake()
        {
            Map = MapData.Load(Resources.Load<TextAsset>("map").text);
            Build();
        }

        // Board position of a slide coordinate: x to the right, z away from the viewer, y up.
        public Vector3 ToWorld(float x, float y) =>
            new Vector3((x - Map.Width / 2f) * Scale, 0f, (Map.Height / 2f - y) * Scale);

        public Vector3 StationPosition(string id)
        {
            var s = Map.StationById(id);
            return s == null ? Vector3.zero : ToWorld(s.X, s.Y);
        }

        void Build()
        {
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "BoardSlab";
            slab.transform.SetParent(transform, false);
            slab.transform.localScale = new Vector3(Map.Width * Scale + 0.8f, 0.3f, Map.Height * Scale + 0.8f);
            slab.transform.localPosition = new Vector3(0, -0.15f, 0);
            slab.GetComponent<Renderer>().sharedMaterial = boardMaterial;
            Destroy(slab.GetComponent<Collider>());

            var lineRoot = new GameObject("Lines").transform;
            lineRoot.SetParent(transform, false);
            for (var li = 0; li < Map.Lines.Count; li++)
            {
                var line = Map.Lines[li];
                var mat = Tinted(lineMaterial, Palette.Hex(line.Color), 1.6f);
                var y = 0.03f + li * 0.004f; // keeps overlapping lines from flickering
                foreach (var seg in line.Segments)
                {
                    for (var i = 0; i + 1 < seg.Count; i++)
                    {
                        var a = PointPosition(seg[i]);
                        var b = PointPosition(seg[i + 1]);
                        AddTube(lineRoot, $"{line.Id}-{i}", a + Vector3.up * y, b + Vector3.up * y, mat);
                    }
                }
            }

            var stationRoot = new GameObject("Stations").transform;
            stationRoot.SetParent(transform, false);
            foreach (var s in Map.Stations)
            {
                var go = new GameObject(s.Id);
                go.transform.SetParent(stationRoot, false);
                go.transform.localPosition = ToWorld(s.X, s.Y);
                var view = go.AddComponent<StationView>();
                view.Build(this, s, s.Interchange || s.Major ? InterchangeRadius : StationRadius);
                stations[s.Id] = view;
            }

            pawnRoot = new GameObject("Pawns").transform;
            pawnRoot.SetParent(transform, false);
        }

        Vector3 PointPosition(LinePoint p)
        {
            if (p.Station != null) return StationPosition(p.Station);
            return ToWorld(p.X ?? 0, p.Y ?? 0);
        }

        void AddTube(Transform parent, string name, Vector3 a, Vector3 b, Material mat)
        {
            var len = Vector3.Distance(a, b);
            if (len < 0.001f) return;
            var tube = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tube.name = name;
            tube.transform.SetParent(parent, false);
            tube.transform.localPosition = (a + b) / 2f;
            tube.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
            tube.transform.localScale = new Vector3(LineRadius * 2, len / 2f, LineRadius * 2);
            tube.GetComponent<Renderer>().sharedMaterial = mat;
            Destroy(tube.GetComponent<Collider>());
        }

        public Material Tinted(Material source, Color c, float emission = 0f)
        {
            var key = $"{source.GetHashCode()}:{ColorUtility.ToHtmlStringRGBA(c)}:{emission}";
            if (tinted.TryGetValue(key, out var m)) return m;
            m = new Material(source);
            m.SetColor("_BaseColor", c);
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * emission);
            }
            tinted[key] = m;
            return m;
        }

        public Material StationMaterial => stationMaterial;
        public Material MarkMaterial => markMaterial;
        public Material PawnMaterial => pawnMaterial;
        public TMP_FontAsset LabelFont => labelFont;

        // ---------- Showing a View ----------

        public void ShowView(View v, Dictionary<string, int> seats)
        {
            var artifacts = v.Artifacts ?? new Dictionary<string, int>();
            foreach (var kv in stations)
            {
                kv.Value.SetExit(v.Exits != null && v.Exits.Contains(kv.Key));
                kv.Value.SetArtifact(artifacts.TryGetValue(kv.Key, out var n) && n > 0);
            }

            var seen = new HashSet<string>();
            var showPawns = v.Phase != Phase.Lobby;
            foreach (var p in v.Players)
            {
                if (!showPawns || p.Role == Role.Spectator || p.Station == null)
                    continue;
                seen.Add(p.Id);
                if (!pawns.TryGetValue(p.Id, out var pawn))
                {
                    var go = new GameObject("Pawn-" + p.Name);
                    go.transform.SetParent(pawnRoot, false);
                    pawn = go.AddComponent<PawnView>();
                    pawns[p.Id] = pawn;
                }
                var seat = seats.TryGetValue(p.Id, out var s) ? s : -1;
                pawn.Show(this, p, seat, p.Id == v.Me);
            }
            foreach (var id in pawns.Keys.Where(id => !seen.Contains(id)).ToList())
            {
                Destroy(pawns[id].gameObject);
                pawns.Remove(id);
            }

            // Pawns sharing a station stand in a small ring around it.
            foreach (var group in v.Players.Where(p => seen.Contains(p.Id)).GroupBy(p => p.Station))
            {
                var list = group.ToList();
                for (var i = 0; i < list.Count; i++)
                {
                    var offset = Vector3.zero;
                    if (list.Count > 1)
                    {
                        var ang = i * Mathf.PI * 2f / list.Count;
                        offset = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * 0.22f;
                    }
                    pawns[list[i].Id].MoveTo(StationPosition(group.Key) + offset);
                }
            }
        }

        // Highlights: what each station is marked as for the current pick (null clears).
        public void SetMarks(IDictionary<string, Color> marks)
        {
            foreach (var kv in stations)
                kv.Value.SetMark(marks != null && marks.TryGetValue(kv.Key, out var c) ? c : (Color?)null);
        }

        public void SetHover(string id)
        {
            foreach (var kv in stations) kv.Value.SetHover(kv.Key == id);
        }
    }
}
