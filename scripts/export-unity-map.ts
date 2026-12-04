// Writes the board (stations, lines, edges) to the Unity project as JSON, so both clients
// read the same map. shared/map.ts stays the source of truth: rerun after the map editor saves.
//   npx tsx scripts/export-unity-map.ts
import { writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { EDGES, EXIT_STATION, EXPRESS_STOPS, LINES, MAP_HEIGHT, MAP_WIDTH, SECOND_EXIT, STATIONS } from '../shared/map.ts';

const out = fileURLToPath(new URL('../unity/CrookedCop/Assets/_Project/Resources/map.json', import.meta.url));

const data = {
  // Board units with the origin top-left and y pointing down, as on slide 20.
  // Unity's y points up: use (x, MAP_HEIGHT - y).
  width: MAP_WIDTH,
  height: MAP_HEIGHT,
  exitStation: EXIT_STATION,
  secondExit: SECOND_EXIT,
  expressStops: EXPRESS_STOPS,
  stations: STATIONS,
  lines: LINES.map((l) => ({
    id: l.id,
    name: l.name,
    color: l.color,
    // Each point is either a station ({ station }) or a bend / off-map stub ({ x, y }).
    segments: l.segments.map((seg) => seg.map((p) => (typeof p === 'string' ? { station: p } : { x: p.x, y: p.y }))),
  })),
  edges: EDGES,
};

writeFileSync(out, JSON.stringify(data, null, 2) + '\n');
console.log(`Wrote ${STATIONS.length} stations, ${LINES.length} lines, ${EDGES.length} edges to ${out}`);
