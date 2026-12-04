# Porting The Crooked Cop to Unity 3D

`unity/CrookedCop/` is the Unity project. The web game in the repo root stays the reference and keeps running
while the port happens.

## Open it

1. Install **Unity Hub** and a **Unity 6 LTS** editor (6000.0.x) with the build modules you want (macOS, Windows,
   iOS, Android, WebGL).
2. Unity Hub → **Add → Add project from disk** → pick `unity/CrookedCop`. Choose the Unity 6 editor when asked.
   Unity creates `ProjectSettings/`, `Library/` and the `.meta` files on first open. Commit `ProjectSettings/` and
   every `.meta` file; `Library/` is ignored.
3. URP is in the package list. After the first open: **Assets → Create → Rendering → URP Asset (with Universal
   Renderer)**, then set it in **Project Settings → Graphics** and **Quality**.
4. If the Package Manager says a version in `Packages/manifest.json` isn't found, let it pick the one for your editor.

## The main decision: keep the server

The web game is server-authoritative. The Supabase `game` edge function runs `shared/engine.ts`, holds the full
state and sends each player only their own view, so secrets never reach a Police player's device. That works the
same for a Unity client:

- **Online play needs no engine port.** Unity calls the same function and gets the same `View` JSON. Web and
  Unity players can even share a room.
- **Facilitator mode** (one device, physical board, no server) runs the engine on the device, so it needs the rules
  in C#. Port `shared/engine.ts` (~1,000 lines) to `Scripts/Core/Engine/`, and port `shared/engine.test.ts` to Unity
  Test Framework tests first, so the C# engine is checked against the same cases.

Suggested order: online client first (smaller, proves the 3D board), then the C# engine for facilitator mode.

## What's here already

| Path | What it is |
| --- | --- |
| `Assets/_Project/Scripts/Core/Protocol.cs` | C# mirror of `shared/types.ts`: `View`, `PublicPlayer`, `Envelope`, `GameAction`, chat. Checked against real engine output. |
| `Assets/_Project/Scripts/Core/MapData.cs` | Loads `Data/map.json`; adjacency, lines at a station, distances. Pure C#, no UnityEngine. |
| `Assets/_Project/Scripts/Net/GameApi.cs` | Create, join, resume, act, tick, chat, kick, swap, leave over HTTP to the `game` function. Sends through `IHttpPost`, so it also runs outside Unity. |
| `Assets/_Project/Scripts/Net/UnityHttp.cs` | `IHttpPost` over UnityWebRequest. |
| `Assets/_Project/Scripts/Net/RealtimeTopic.cs` | Small Supabase Realtime client (Phoenix channels) for the player's `cc-<token>` topic, with heartbeat and reconnect. Not for WebGL. |
| `Assets/_Project/Scripts/Net/GameSession.cs` | The Unity version of `useSupabaseGame.ts`: one MonoBehaviour holding the latest `View`, chat, server clock offset and saved session, firing `ViewChanged` / `ChatChanged` / `Error` / `Left` on the main thread, and sending phase-timer ticks. |
| `Assets/_Project/Data/map.json` | The board, exported from `shared/map.ts`. |
| `Assets/_Project/Art/` | Copy of `public/assets` (cards, pawns, role art, tiles, rails, logos). |
| `Packages/manifest.json` | URP, Input System, uGUI + TextMeshPro, Newtonsoft JSON, Timeline, Test Framework. |

`shared/map.ts` stays the source of truth for the map. After the map editor saves, run:

```bash
npx tsx scripts/export-unity-map.ts
```

Board coordinates are 1920×1080 with y pointing down. On a 3D table, a station sits at
`(x / 100, 0, (1080 - y) / 100)` or similar: pick one scale and keep it in one place.

## Still to build

### Using GameSession

Add an empty GameObject with `GameSession` to the first scene. Then from any script:

```csharp
var game = GameSession.Instance;
game.ViewChanged += view => board.Show(view);
await game.Create("Ana");                    // or Join("ABCD", "Ana")
await game.Act(GameAction.Search("guadalupe"));
float? left = game.SecondsLeft;              // for the timer display
```

A restarted app resumes its room automatically (the session is in PlayerPrefs).

### Not yet checked

- The `game` function's host, `hxoubdwmvrecptxzrzzp.supabase.co`, stopped resolving (NXDOMAIN) on 2026-12-04, so
  the live end-to-end test (create a room, join, receive pushed views and chat) couldn't run. The web build can't
  play online either until the project is back. The C# code compiles and runs up to the network call.
- `GameSession` and `UnityHttp` use UnityEngine and have only been checked by reading; they compile once Unity
  opens the project.
- WebGL: `RealtimeTopic` uses `System.Net.WebSockets`, which WebGL lacks. A WebGL build needs a small
  JavaScript WebSocket bridge behind the same events.

### Web file → Unity piece

| Web (`src/`) | Unity |
| --- | --- |
| `components/Board.tsx`, `Rails.tsx`, `StationLabels.tsx`, `BoardLegend.tsx` | 3D board scene built from `map.json`: station meshes, rail splines per line, world-space labels |
| `components/BoardPanZoom.tsx`, `usePanZoom.ts` | Orbit / pan / zoom camera (Cinemachine or a small rig) with touch and mouse |
| `components/Token.tsx` | Pawn prefabs per role, seat colour ring, move animation along the path |
| `components/StationPopover.tsx`, `game/selection.ts`, `game/route.ts` | Raycast station picking, legal-move highlighting, route preview |
| `components/ActionDock.tsx` | Action bar: Move, Express, Search, Arrest, Ultimate, Stealth, Sabotage, End turn |
| `components/Envelopes.tsx`, `game/envelopeHighlight.ts` | Envelope cards; highlight the stations a result mentions |
| `components/Panels.tsx`, `StatusStrip.tsx`, `GameClock.tsx` | HUD: players, phase, round track, timers, log |
| `components/Chat.tsx`, `shared/chat.ts` | Chat panel with All / Police / Heisters / DM tabs |
| `components/RulesSettings.tsx` | Lobby settings screen (host only) |
| `screens/Home.tsx`, `Lobby.tsx`, `GameScreen.tsx` | Scenes or UI states: Home, Lobby, Game |
| `screens/TableLobby.tsx`, `TableScreen.tsx`, `net/useTableGame.ts` | Facilitator mode (needs the C# engine) |
| `screens/DisplayScreen.tsx`, `CopsScreen.tsx`, `net/tableLink.ts` | Table display and Cops device, linked by Realtime broadcast |
| `game/sound.ts`, `SoundControl.tsx` | AudioMixer + clips (the web version synthesises its sounds, so these need recording or sourcing) |
| `net/useSupabaseGame.ts` | `GameApi` + Realtime + a `GameSession` MonoBehaviour that holds the latest `View` and raises events |
| `editor/MapEditor.tsx` | Stays on the web. Export to Unity with the script above |
| `shared/botBrain.ts`, `server/bots.ts` | Keep using the Node bots to fill test rooms (`npm run bots:online -- CODE 3`) |

### Rules to respect in the client

- Never show what the `View` doesn't contain. The client shouldn't work anything out from hidden state.
- The server validates every action, so client-side checks are only for highlighting and nicer error text.
- The game decisions in the web README ("Rule interpretations") apply unchanged.
