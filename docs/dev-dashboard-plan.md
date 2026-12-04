# Dev dashboard: plan

A page only you can open, from any device once signed in, to watch live rooms, step into any seat, and set off a jump scare on one
player's screen or a whole room. The jump-scare sound file comes later; everything is built to work
before it exists.

## What already exists

- **Server (`supabase/functions/game/index.ts`)**: `devRooms` (rooms updated in the last 12 hours, with
  players, roles and status) and `devImpersonate` (a second token for any seat). Both check
  `DEV_IMPERSONATE_KEY`, a function secret of at least 32 characters, compared in constant time.
- **Relay (`vite.config.ts`, `devImpersonateRelay`)**: the Vite dev server adds the key, so the key
  never reaches a browser, and it only answers requests from this machine.
- **Panel (`src/components/DevImpersonate.tsx`)**: a small in-game panel that lists rooms and switches
  seats. It's on only with `VITE_DEV_IMPERSONATE=1`.
- **Delivery**: every player listens on a private Realtime topic, `cc-<their secret token>`, so the
  server can reach one player or every player in a room. Web and Unity clients both use it.

## Who can open it: you, signed in, from anywhere

Decided: the dashboard lives in the deployed site (Vercel) at `/dev`, so it works from your phone
during a game night. Only your account gets in.

- **Sign-in**: Supabase Auth with a one-time code sent to your email. No password to leak, and no
  OAuth app to set up. After your account exists, turn off new sign-ups in the Supabase dashboard
  (Authentication → Sign In / Providers). The game doesn't use accounts, so nothing else depends on
  sign-ups.
- **Who counts as you**: the function secret `DEV_ADMIN_USER_ID` holds your account's user id. Every
  dev request carries your sign-in token; the function checks it with Supabase (`auth.getUser`) and
  compares the id. Anyone else, or an expired token, is refused.
- **The page shows nothing until the server agrees**: after sign-in, `/dev` asks the function
  `devWhoami` and draws the dashboard only if the answer is yes. Hiding things in the page is not
  the protection; the check on every request is.
- **Kept apart from the game**: the dashboard's code loads only on `/dev`, with its own Supabase
  client that remembers the sign-in (the game's client keeps `persistSession: false`). Players never
  download it.
- **Optional, stronger**: require a second factor (an authenticator app) on your account, and have
  the function insist on it (the token's `aal` is `aal2`).
- **Local use keeps working**: the function accepts either your signed-in token or the existing
  `DEV_IMPERSONATE_KEY` from the local Vite relay, so the in-game dev panel on this computer is
  unchanged.

## Server changes

1. **`devRooms`**: also return when each room started, how many players are online, the phase timer,
   and the facilitator if there is one. Add a `devRoom { code }` request that returns one room's full
   state as a god view, for the room's detail screen.
2. **`devScare { code, playerId?, mode, loud }`**: sends a `scare` event, `{ id, sound: 'jumpscare', mode, loud }`, to that
   player's topics, or to every player in the room when `playerId` is left out. It leaves nothing in
   the game log or chat, so players can't tell where it came from. Limit it to one scare per room
   every 10 seconds, so a double click can't fire it twice.
3. **The check**: a `checkDev(request)` that passes with either a signed-in token for
   `DEV_ADMIN_USER_ID` (from the `Authorization` header) or the existing dev key. It replaces
   `checkDevKey` in all the dev requests. Add `devWhoami`, which only runs this check. The function
   keeps `verify_jwt = false`, because players don't sign in; the check is done in code.
4. **The relay**: allow `devRoom` and `devScare` through, next to the three existing requests.
5. **Secrets**: set `DEV_ADMIN_USER_ID` with `supabase secrets set`, then deploy with
   `npm run deploy:fn`.

## The dashboard page (`/dev`)

- **Rooms list**: code, phase, round, players online and total, how long it has run. Refreshes every
  5 seconds. Rooms with nobody online are greyed out.
- **Room detail**: each player's seat colour, name, role, station, status and whether they're online,
  plus the room's log.
- **Impersonate**: opens the game as that seat in a new tab, using the existing `devImpersonate`
  token flow and the token memory in `DevImpersonate.tsx`.
- **Jump scare**: a button beside each player ("Scare") and one for the room ("Scare everyone"). The
  room-wide button asks you to confirm first. Afterwards the page shows who it went to.
- **Scare options**, set next to the buttons:
  - **Mode**: *Flash and sound* (default), or *Sound only*, which plays the sound with nothing on
    screen.
  - **Max volume**: off by default. When on, each device plays as loud as it's allowed to (see
    "How loud it can get" below).
- The in-game panel from `DevImpersonate.tsx` can link to `/dev` instead of listing rooms itself.

## Playing the scare

**Web** (`src/net/useSupabaseGame.ts`, a new `src/components/JumpScare.tsx`): on a `scare` event,
play the sound and show a full-screen flash for about 1.5 seconds. Load the sound when the game
opens, so it plays without delay. The browser only allows sound after the player has clicked on the
page, which every player has done by the time they're in a game.

**Unity** (`GameSession.cs`, `SoundDirector.cs`, `GameUI.cs`): `GameSession` raises a `Scare` event.
`SoundDirector` plays `Resources/Audio/jumpscare`, and `GameUI` shows the same flash.

In *Sound only* mode both clients skip the flash and just play the sound.

### How loud it can get

| Where | Max volume does | Why |
| --- | --- | --- |
| Web (any browser, phone or PC) | The sound at full level inside the game, even with the game's music and sound turned off | Browsers can't change the device's volume, and can't play through a muted phone |
| Unity on Android | Sets the phone's media volume to full, plays, then puts it back | Android lets apps set their own media volume (`AudioManager.setStreamVolume`, no permission needed). It can't override Do Not Disturb or silent mode |
| Unity on Windows | Sets the PC's master volume to full and unmutes, plays, then puts it back | Through Windows' Core Audio (`IAudioEndpointVolume`), with a small native call from C# |
| Unity on Mac | Same idea through Core Audio, if you want it | Possible, but needs a native plugin; not planned unless you ask |
| Unity on iPhone | Game level only | iOS doesn't let apps change the system volume |

Putting the volume back afterwards matters: a phone left at full volume would blast the next
notification too. A full-volume scare can also hurt in headphones, so Max volume stays a choice
per scare, not the default.

**Until the sound file exists**, both clients show the flash only, and Unity logs one warning. The file
goes in two places:

- Web: `public/assets/sfx/jumpscare.mp3`
- Unity: `unity/CrookedCop/Assets/_Project/Resources/Audio/jumpscare.wav`

## Checking it works

- With a room of bots (`npm run bots:online -- CODE 3`) and two browser tabs plus Unity, scare one
  player: only that player's screen reacts. Then scare the room: every screen reacts.
- Signed out, `/dev` shows only the sign-in form. A second test account (made before sign-ups are
  turned off) is refused by every dev request, even when it calls the function directly.
- Sound only: no flash. Max volume on an Android phone and a Windows PC: volume jumps to full during
  the sound and returns to where it was.
- A second scare within 10 seconds is refused.
- Nothing appears in the room's log or chat.

## Build order

1. Server: `checkDev`, `devWhoami`, `devRoom`, `devScare` and its limit. Deploy.
2. Web: the `/dev` sign-in, rooms list and room detail. Deploy to Vercel.
3. The scare on the web client, then Unity, with the flash-only fallback and Sound only mode.
4. Max volume: Android (Java call from C#), then Windows (Core Audio).
5. Your account: sign in once, put your user id in `DEV_ADMIN_USER_ID`, turn off sign-ups.
6. Run the checks above.

## Smaller choices (defaults unless you say otherwise)

- **Muted players**: the scare plays even with the game's sound turned off. Say if it should follow
  the sound setting instead.
- **The flash**: a short red-black strobe. It can be a picture instead once you have one.
- **Facilitator mode**: rooms run from a facilitator device (the table display) are scared on the
  display as well as on the players' devices.
