// The board, read from Resources/map.json (exported from shared/map.ts by scripts/export-unity-map.ts).
// Pure C#, no UnityEngine, so it can be unit-tested anywhere.
using System.Collections.Generic;
using System.Linq;

namespace CrookedCop.Core
{
    public class Point2 { public float X; public float Y; }

    public class Station
    {
        public string Id;
        public string Name;
        public float X;
        public float Y; // y points down, as on the slide
        public string Label; // n s e w ne nw se sw
        public bool Interchange;
        public bool Exit;
        public bool Major;
        public float? FontSize;
        public Point2 LabelOffset;
        public float? LabelAngle;
    }

    // A point on a line: a station, or a bend / off-map stub.
    public class LinePoint
    {
        public string Station;
        public float? X;
        public float? Y;
    }

    public class Line
    {
        public string Id;
        public string Name;
        public string Color; // #rrggbb
        public List<List<LinePoint>> Segments;
    }

    public class Edge { public string A; public string B; public string Line; }

    public class MapData
    {
        public float Width;
        public float Height;
        public string ExitStation;
        public string SecondExit;
        public int ExpressStops;
        public List<Station> Stations;
        public List<Line> Lines;
        public List<Edge> Edges;

        Dictionary<string, Station> byId;
        Dictionary<string, List<(string to, string line)>> adj;

        public static MapData Load(string json)
        {
            var m = CrookedCopJson.Deserialize<MapData>(json);
            m.byId = m.Stations.ToDictionary(s => s.Id);
            m.adj = m.Stations.ToDictionary(s => s.Id, _ => new List<(string, string)>());
            foreach (var e in m.Edges)
            {
                m.adj[e.A].Add((e.B, e.Line));
                m.adj[e.B].Add((e.A, e.Line));
            }
            return m;
        }

        public Station StationById(string id) => byId.TryGetValue(id, out var s) ? s : null;

        public List<string> ExitsFor(int seats) =>
            seats >= 7 ? new List<string> { ExitStation, SecondExit } : new List<string> { ExitStation };

        public IEnumerable<(string to, string line)> Adjacent(string id) => adj[id];

        public List<string> LinesAt(string id) => adj[id].Select(a => a.line).Distinct().ToList();

        public List<string> Neighbours(string id) => adj[id].Select(a => a.to).Distinct().ToList();

        public bool IsAdjacent(string a, string b, string line = null) =>
            adj[a].Any(x => x.to == b && (line == null || x.line == line));

        // Hops from start to every station (breadth-first).
        public Dictionary<string, int> DistancesFrom(string start)
        {
            var dist = new Dictionary<string, int> { [start] = 0 };
            var queue = new Queue<string>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                foreach (var (to, _) in adj[cur])
                {
                    if (dist.ContainsKey(to)) continue;
                    dist[to] = dist[cur] + 1;
                    queue.Enqueue(to);
                }
            }
            return dist;
        }

        public int Distance(string a, string b) => DistancesFrom(a).TryGetValue(b, out var d) ? d : int.MaxValue;
    }
}
