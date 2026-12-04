// Which stations a player can pick right now: a C# port of src/game/selection.ts.
// Only for highlighting and building routes; the server checks every action again.
using System.Collections.Generic;
using System.Linq;

namespace CrookedCop.Core
{
    public enum PickMode { None, Start, Move, Express, Search, Arrest }

    public static class Moves
    {
        // One step of an Express ride: the lines the ride can be on after prev -> st, or null if
        // the step isn't allowed. It keeps to its line but may change lines at an interchange.
        public static HashSet<string> ExpressStep(MapData map, string prev, string st, HashSet<string> lines)
        {
            var shared = new HashSet<string>(map.Adjacent(prev).Where(n => n.to == st).Select(n => n.line));
            if (shared.Count == 0) return null;
            if (lines == null) return shared;
            var stay = new HashSet<string>(lines.Where(shared.Contains));
            if (stay.Count > 0) return stay;
            return map.StationById(prev).Interchange ? shared : null;
        }

        static HashSet<string> ExpressLines(MapData map, string from, List<string> path)
        {
            HashSet<string> lines = null;
            var prev = from;
            foreach (var st in path)
            {
                lines = ExpressStep(map, prev, st, lines);
                prev = st;
            }
            return lines;
        }

        public static PublicPlayer Me(View v) => v.Players.FirstOrDefault(p => p.Id == v.Me);

        public static List<string> Candidates(MapData map, View view, PickMode mode, List<string> path)
        {
            var me = Me(view);
            var here = me?.Station;
            if (mode == PickMode.Start)
            {
                var isHeister = view.MyRole == Role.Heister || me?.Role == Role.Heister;
                var artifacts = view.Artifacts?.Keys.ToList() ?? new List<string>();
                return map.Stations
                    .Where(s => !(isHeister && view.Exits.Contains(s.Id)))
                    .Where(s => !(isHeister && artifacts.Any(a => map.Distance(s.Id, a) < 3)))
                    .Select(s => s.Id).ToList();
            }
            if (here == null) return new List<string>();
            var last = path.Count > 0 ? path[path.Count - 1] : here;
            var visited = new HashSet<string>(path) { here };
            switch (mode)
            {
                case PickMode.Move:
                    if (path.Count >= 2) return new List<string>();
                    return map.Neighbours(last).Where(s => !visited.Contains(s)).ToList();
                case PickMode.Express:
                {
                    if (path.Count >= map.ExpressStops) return new List<string>();
                    var lines = ExpressLines(map, here, path);
                    return map.Adjacent(last)
                        .Where(n => !visited.Contains(n.to) && ExpressStep(map, last, n.to, lines) != null)
                        .Select(n => n.to).Distinct().ToList();
                }
                case PickMode.Search:
                {
                    var dist = map.DistancesFrom(here);
                    return map.Stations.Where(s => dist.TryGetValue(s.Id, out var d) && d <= view.Settings.SearchRange)
                        .Select(s => s.Id).ToList();
                }
                case PickMode.Arrest:
                {
                    var dist = map.DistancesFrom(here);
                    return map.Stations.Select(s => s.Id).Where(s =>
                        view.Exits.Contains(s) ? s == here : dist.TryGetValue(s, out var d) && d <= 2).ToList();
                }
                default:
                    return new List<string>();
            }
        }

        // The best legal route to target in one move. Heisters prefer routes that pick up
        // Artifacts, then the shortest one.
        public static List<string> PathTo(MapData map, View view, PickMode mode, string target)
        {
            List<string> best = null;
            var bestScore = -1;
            void Walk(List<string> path)
            {
                foreach (var st in Candidates(map, view, mode, path))
                {
                    var next = new List<string>(path) { st };
                    if (st != target)
                    {
                        Walk(next);
                        continue;
                    }
                    // Express only collects at its last stop.
                    var stops = mode == PickMode.Express ? new List<string> { st } : next;
                    var score = stops.Count(s => view.Artifacts != null && view.Artifacts.TryGetValue(s, out var n) && n > 0);
                    if (best == null || score > bestScore || (score == bestScore && next.Count < best.Count))
                    {
                        best = next;
                        bestScore = score;
                    }
                }
            }
            Walk(new List<string>());
            return best;
        }

        public static bool IsOfficer(Role r) => r == Role.Police || r == Role.Traitor;

        // Whether this player still has something to do in the current phase.
        public static bool ActsThisPhase(Phase phase, PublicPlayer p)
        {
            if (p.Status != PlayerStatus.Active || p.Role == Role.Spectator) return false;
            switch (phase)
            {
                case Phase.Heister: return p.Role == Role.Heister;
                case Phase.Police: return IsOfficer(p.Role) && !p.SkipsPolice;
                case Phase.Info: return IsOfficer(p.Role);
                case Phase.Setup: return true;
                default: return false;
            }
        }

        // The station's name, with its line(s) when the name isn't unique on the map.
        public static string StationLabel(MapData map, string id)
        {
            var st = map.StationById(id);
            if (st == null) return id;
            if (map.Stations.Count(s => s.Name == st.Name) == 1) return st.Name;
            var names = map.LinesAt(id).Select(l => map.Lines.First(x => x.Id == l).Name);
            return $"{st.Name} ({string.Join("/", names)})";
        }

        public static int EscapeTarget(GameSettings s) => (s.ArtifactCount + 1) / 2;
    }
}
