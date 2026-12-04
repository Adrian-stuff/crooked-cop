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
- **Cops device** connects to a table running in the web facilitator. Link devices in the facilitator's browser,
  then select **Cops device** on the Unity home screen and enter the six-character device code. During the Police
  Phase, officers take turns on that device. Each officer gets a private envelope screen before handing it on.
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

## What runs now (checked 2026-12-04)

Open `CrookedCop/Assets/_Project/Scenes/Main.unity` and press Play. Create a room, then fill it with bots:

```bash
npm run bots:online -- CODE 3
```

Checked against the live server with 3 bots, three full games: create, lobby, short settings, start,
setup pick + Lock in, Police Move turns (the server confirmed each move), Information ready, game end
(win/lose text), Play again back to the lobby, and resume after restarting Play mode. No console errors.

The scene is generated: after changing the HUD layout or materials, run **Crooked Cop → Rebuild Main Scene**
(`Assets/_Project/Editor/SceneBuilder.cs`). Colours all live in `Scripts/Core/Palette.cs`.

| Piece | Script |
| --- | --- |
| Board, rails, stations, marks: the web's own art laid flat (`Resources/Board/`) | `Scripts/Board/BoardView.cs`, `StationView.cs` |
| Tokens (shield / diamond like `Token.tsx`), slide animation, name tags | `Scripts/Board/PawnView.cs` |
| Token sprites, generated from the `Token.tsx` shapes | **Crooked Cop → Generate Token Art** (`Editor/TokenArt.cs`) |
| Import settings for board and UI art | `Editor/ArtImporter.cs` |
| Fonts (Lilita One, Inter; OFL, in `Fonts/`) as TextMeshPro assets, and the rounded panel sprites (`Art/ui/`) | **Crooked Cop → Build UI Kit** (`Editor/UiKit.cs`) |
| HUD: top bar, players roster, dispatch log, envelopes, action dock, phase banner | `Editor/SceneBuilder.cs` (layout), `Scripts/UI/GameUI.cs` (contents) |
| Tap/drag/pinch/scroll camera, follows your own token ("Me" recentres) | `Scripts/Board/BoardInput.cs` + Cinemachine `BoardCam` |
| Music, chime, timer ticks, role stingers (offline port of `sound.ts`) | `Scripts/Audio/Synth.cs`, `SoundBank.cs`, `SoundDirector.cs` |
| Jump scare from the dev dashboard (`JumpScare.tsx`): sound, flash, and Max volume raising the device volume on Android and Windows | `GameSession.Scared`, `SoundDirector.OnScare`, `Scripts/Audio/DeviceVolume.cs`, `Scripts/UI/ScareFlash.cs`; sound file goes in `Resources/Audio/jumpscare` |
| Settings window (volume, music, effects, camera follow / angle / smoothing, fullscreen), replacing the Music and Sound buttons | `Scripts/UI/SettingsPanel.cs`; camera settings live in `BoardInput`, which also does all the camera smoothing |
| Chat: All / Police / Heisters / DM tabs, unread counts | `Scripts/UI/ChatUI.cs` |
| Role card on deal | `Scripts/UI/GameUI.cs` |
| Turn rules for highlighting (port of `selection.ts`) | `Scripts/Core/Moves.cs` |
| Screens and taps → actions | `Scripts/GameController.cs` |
| Home, Lobby, HUD, End screens | `Scripts/UI/GameUI.cs` (uGUI + TextMeshPro) |

### Feature gaps compared with the web game

Source audit for Unity Playtest 4 `(v0.1.0-playtest.4)`. Unity already has room rules, audio settings,
Team Ping, and the Cops Device for browser-run tables.

#### Gameplay and lobby

| Feature | Remaining Unity work |
| --- | --- |
| Accusations and voting | Let officers call a vote, vote guilty or innocent, change their vote, and see the tally and verdict. [Web action dock](../src/components/ActionDock.tsx#L354) |
| Special abilities | Add Heister Stealth Mode and expose Ultimate Scan and Sabotage in regular online rooms. Cops Device already has the two police abilities. [Web action dock](../src/components/ActionDock.tsx#L206) |
| Manual Move and Express routes | Let online players pick stops, undo the last stop, and confirm the route. Cops Device already supports this. Regular online play sends an automatically chosen route when the player taps a destination. [Web route selection](../src/screens/GameScreen.tsx#L98) |
| Lobby and host controls | Add invite-link copying, the option to spectate or sit out as the all-seeing host, player removal, and an in-lobby Add bot button. Add seat swaps so a host can bring in a spectator for an AFK or disconnected player. [Web lobby](../src/screens/Lobby.tsx) · [Seat swaps](../src/components/Panels.tsx#L96) |

#### Board and tabletop

| Feature | Remaining Unity work |
| --- | --- |
| Investigation tools | Add envelope filters and board overlays for swept stations, scan results, last-seen positions, and Heister trails, using the information the player's view allows. [Web envelopes](../src/components/Envelopes.tsx#L141) · [Web board](../src/screens/GameScreen.tsx#L191) |
| Match feedback | Add dedicated arrest result cards, round recaps, a visual round track, a timer progress bar, and elapsed match time. [Arrest cards](../src/components/Panels.tsx#L160) · [Round recap](../src/components/ActionDock.tsx#L87) · [Status strip](../src/components/StatusStrip.tsx#L42) |
| Board controls | Add a station action menu, player focus, a name-tag toggle, and map-only fullscreen with its own chat panel. [Web game screen](../src/screens/GameScreen.tsx#L126) |
| Table Display | Add the public companion screen for a browser-run table. It shows the board, timer, round progress, and dispatch log. [Web Table Display](../src/screens/DisplayScreen.tsx#L35) |
| Offline Facilitator Mode | Add native table hosting, turn recording, timer controls, undo, notes, and game-record export. Offline hosting needs a C# rules engine. [Web facilitator controls](../src/screens/TableScreen.tsx#L76) |

#### Other port work

- Telemetry.
- WebGL: `RealtimeTopic` uses `System.Net.WebSockets`, which WebGL lacks. A WebGL build needs a small
  JavaScript WebSocket bridge behind the same events.

### Editor notes

The project renders in linear colour, so even slightly transparent panels let bright text behind them
show through strongly. Keep HUD panels opaque.


Scripts don't survive a recompile during Play mode (the session drops its connection). Stop Play before
editing, or set **Preferences → General → Script Changes While Playing → Recompile After Finished Playing**.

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
| `game/sound.ts`, `SoundControl.tsx` | `Scripts/Audio/`: the same recipes rendered into AudioClips at startup |
| `net/useSupabaseGame.ts` | `GameApi` + Realtime + a `GameSession` MonoBehaviour that holds the latest `View` and raises events |
| `editor/MapEditor.tsx` | Stays on the web. Export to Unity with the script above |
| `shared/botBrain.ts`, `server/bots.ts` | Keep using the Node bots to fill test rooms (`npm run bots:online -- CODE 3`) |

### Rules to respect in the client

- Never show what the `View` doesn't contain. The client shouldn't work anything out from hidden state.
- The server validates every action, so client-side checks are only for highlighting and nicer error text.
- The game decisions in the web README ("Rule interpretations") apply unchanged.
