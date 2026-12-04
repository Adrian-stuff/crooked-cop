import { useCallback, useEffect, useRef, useState } from 'react';
import type { Session as AuthSession } from '@supabase/supabase-js';
import type { LogEntry, PublicPlayer } from '../../shared/types';
import { stationLabel } from '../../shared/map';
import { isScareSound, SCARE_SOUNDS } from '../../shared/scareSounds';
import type { ScareSound } from '../../shared/scareSounds';
import { seatIdentities, SPECTATOR_IDENTITY } from '../game/identity';
import { devCall, devSb } from './devClient';
import { handOffSeat } from './handoff';
import './dev.css';

// The dev dashboard (?dev): live rooms, any room's players and log, taking over any seat in a new tab,
// and jump scares. Only the account in the function's DEV_ADMIN_USER_ID secret gets past devWhoami,
// and the function checks that again on every request; this page holds no secrets.

interface RoomSummary {
  code: string;
  phase: string;
  round: number;
  maxRounds?: number;
  startedAt?: number | null;
  updatedAt?: number;
  players: { id: string; name: string; role: string; label?: string; status: string; connected: boolean; afk: boolean }[];
}

interface RoomDetail {
  code: string;
  phase: string;
  round: number;
  maxRounds: number;
  deadline: number | null;
  startedAt: number | null;
  winner: string | null;
  endReason: string | null;
  announcedTaken: number;
  policeTurn: string | null;
  players: {
    id: string; name: string; isHost: boolean; role: string; label?: string; status: string; station: string | null;
    carried: number; connected: boolean; afk: boolean; done: boolean; devices: number;
  }[];
  log: LogEntry[];
}

type ScareMode = 'flash' | 'sound';

const ROLE: Record<string, string> = { heister: 'Heister', police: 'Police', traitor: 'Crooked Cop', spectator: 'Spectator', unknown: '—' };
const PHASE: Record<string, string> = { lobby: 'Lobby', setup: 'Setup', heister: 'Heister Phase', police: 'Police Phase', info: 'Information', ended: 'Ended' };

function ago(ms?: number | null) {
  if (!ms) return '';
  const m = Math.round((Date.now() - ms) / 60_000);
  return m < 1 ? 'just now' : m < 60 ? `${m} min ago` : `${Math.floor(m / 60)} h ${m % 60} min ago`;
}

export default function DevDashboard() {
  const [auth, setAuth] = useState<AuthSession | null | undefined>(undefined);
  const [allowed, setAllowed] = useState<boolean | null>(null);
  const [whyNot, setWhyNot] = useState<string | null>(null);

  useEffect(() => {
    const sb = devSb();
    sb.auth.getSession().then(({ data }) => setAuth(data.session));
    const { data } = sb.auth.onAuthStateChange((_e, s) => setAuth(s));
    return () => data.subscription.unsubscribe();
  }, []);

  // Ask the server before showing anything: hiding the page isn't the protection, its check is.
  useEffect(() => {
    if (!auth) { setAllowed(null); return; }
    setAllowed(null);
    devCall({ op: 'devWhoami' }).then(() => setAllowed(true)).catch((e: Error) => { setAllowed(false); setWhyNot(e.message); });
  }, [auth]);

  const signOut = () => devSb().auth.signOut();

  if (auth === undefined) return <div className="splash">Loading…</div>;
  if (!auth) return <SignIn />;
  if (allowed === null) return <div className="splash">Checking access…</div>;
  if (!allowed) {
    return (
      <main className="dev-dash dev-center">
        <section className="panel dev-card">
          <h1>Not allowed</h1>
          <p>{whyNot}</p>
          <p className="muted small">Signed in as {auth.user.email}. If this is your account, set this as the
            game function's <code>DEV_ADMIN_USER_ID</code> secret:</p>
          <code className="dev-id">{auth.user.id}</code>
          <button className="btn" onClick={signOut}>Sign out</button>
        </section>
      </main>
    );
  }
  return <Dashboard email={auth.user.email ?? ''} onSignOut={signOut} />;
}

// Sign-in by email: a one-time code to type in, or the link in the same email.
function SignIn() {
  const [email, setEmail] = useState('');
  const [code, setCode] = useState('');
  const [sent, setSent] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const send = async () => {
    setBusy(true); setError(null);
    const { error } = await devSb().auth.signInWithOtp({ email: email.trim(), options: { emailRedirectTo: `${location.origin}/?dev` } });
    setBusy(false);
    if (error) setError(error.message); else setSent(true);
  };
  const verify = async () => {
    setBusy(true); setError(null);
    const { error } = await devSb().auth.verifyOtp({ email: email.trim(), token: code.trim(), type: 'email' });
    setBusy(false);
    if (error) setError(error.message);
  };

  return (
    <main className="dev-dash dev-center">
      <section className="panel dev-card">
        <h1>Dev dashboard</h1>
        {!sent ? (
          <form onSubmit={(e) => { e.preventDefault(); send(); }}>
            <label className="field"><span>Email</span>
              <input type="email" autoComplete="email" value={email} onChange={(e) => setEmail(e.target.value)} required />
            </label>
            <button className="btn primary big" disabled={busy || !email.trim()}>Email me a sign-in code</button>
          </form>
        ) : (
          <form onSubmit={(e) => { e.preventDefault(); verify(); }}>
            <p className="muted small">Sent to {email}. Type the code from the email, or open its link on this device.</p>
            <label className="field"><span>Code</span>
              <input inputMode="numeric" autoComplete="one-time-code" value={code} onChange={(e) => setCode(e.target.value)} />
            </label>
            <button className="btn primary big" disabled={busy || code.trim().length < 6}>Sign in</button>
            <button type="button" className="btn ghost small" onClick={() => setSent(false)}>Use another email</button>
          </form>
        )}
        {error && <p className="dev-error">{error}</p>}
      </section>
    </main>
  );
}

function Dashboard({ email, onSignOut }: { email: string; onSignOut: () => void }) {
  const [rooms, setRooms] = useState<RoomSummary[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [open, setOpen] = useState<string | null>(null);
  const [mode, setMode] = useState<ScareMode>('flash');
  const [loud, setLoud] = useState(false);
  const [sound, setSound] = useState<ScareSound>(SCARE_SOUNDS[0].id);
  const [previewError, setPreviewError] = useState(false);
  const preview = useRef<HTMLAudioElement>(null);

  useEffect(() => {
    const audio = preview.current;
    return () => audio?.pause();
  }, []);

  const previewSound = () => {
    const audio = preview.current;
    if (!audio) return;
    setPreviewError(false);
    audio.volume = 0.35;
    audio.currentTime = 0;
    audio.play().catch((error: DOMException) => {
      if (error.name !== 'AbortError') setPreviewError(true);
    });
  };

  const load = useCallback(() => {
    devCall<{ rooms: RoomSummary[] }>({ op: 'devRooms' }).then((r) => { setRooms(r.rooms); setError(null); }).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(() => {
    load();
    const id = setInterval(load, 5000);
    return () => clearInterval(id);
  }, [load]);

  return (
    <main className="dev-dash">
      <header className="dev-top">
        <strong className="brand">Crooked Cop · Dev</strong>
        <span className="muted small">{email}</span>
        <button className="btn ghost small" onClick={onSignOut}>Sign out</button>
      </header>

      <section className="panel dev-scare-opts" aria-label="Jump scare options">
        <strong>Jump scare</strong>
        <div className="dev-scare-sound">
          <label>Sound
            <select value={sound} onChange={(e) => {
              if (!isScareSound(e.target.value)) return;
              preview.current?.pause();
              setPreviewError(false);
              setSound(e.target.value);
            }}>
              {SCARE_SOUNDS.map(({ id, label }) => <option key={id} value={id}>{label}</option>)}
            </select>
          </label>
          <button className="btn small" type="button" onClick={previewSound}>Preview</button>
        </div>
        <audio ref={preview} src={`/assets/sfx/${sound}.mp3`} preload="none" />
        <label><input type="radio" name="mode" checked={mode === 'flash'} onChange={() => setMode('flash')} /> Flash and sound</label>
        <label><input type="radio" name="mode" checked={mode === 'sound'} onChange={() => setMode('sound')} /> Sound only</label>
        <label title="Game level on the web and iPhone. The Unity app on Android and Windows turns the device's own volume up for the scare, then back.">
          <input type="checkbox" checked={loud} onChange={(e) => setLoud(e.target.checked)} /> Max volume
        </label>
        {previewError && <p className="dev-error" role="status">Couldn’t play the preview.</p>}
      </section>

      {error && <p className="dev-error">{error}</p>}
      <div className="dev-layout">
        <section className="panel dev-rooms">
          <h3>Rooms <span className="muted small">last 24 hours</span></h3>
          {rooms === null && !error && <p className="muted small">Loading…</p>}
          {rooms?.length === 0 && <p className="muted small">No rooms in the last 24 hours.</p>}
          <ul>
            {rooms?.map((r) => {
              const online = r.players.filter((p) => p.connected).length;
              return (
                <li key={r.code}>
                  <button className={`dev-room ${open === r.code ? 'selected' : ''} ${online ? '' : 'idle'}`} onClick={() => setOpen(r.code)}>
                    <span className="dev-code">{r.code}</span>
                    <span>{PHASE[r.phase] ?? r.phase}{r.phase !== 'lobby' && r.maxRounds ? ` · R${r.round}/${r.maxRounds}` : ''}</span>
                    <span className="muted small">{online}/{r.players.length} online · {ago(r.updatedAt)}</span>
                  </button>
                </li>
              );
            })}
          </ul>
        </section>
        {open ? <RoomPanel key={open} code={open} mode={mode} loud={loud} sound={sound} /> : <section className="panel dev-room-detail muted">Pick a room.</section>}
      </div>
    </main>
  );
}

function RoomPanel({ code, mode, loud, sound }: { code: string; mode: ScareMode; loud: boolean; sound: ScareSound }) {
  const [room, setRoom] = useState<RoomDetail | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [note, setNote] = useState<string | null>(null);
  const [coolUntil, setCoolUntil] = useState(0);
  const [, setNow] = useState(0);

  const load = useCallback(() => {
    devCall<RoomDetail>({ op: 'devRoom', code }).then((r) => { setRoom(r); setError(null); }).catch((e: Error) => setError(e.message));
  }, [code]);
  useEffect(() => {
    load();
    const id = setInterval(load, 4000);
    return () => clearInterval(id);
  }, [load]);
  // Redraw while a scare is cooling down, so the buttons come back on time.
  useEffect(() => {
    if (coolUntil <= Date.now()) return;
    const id = setInterval(() => setNow(Date.now()), 500);
    return () => clearInterval(id);
  }, [coolUntil]);
  const cooling = coolUntil > Date.now();

  const scare = (playerId?: string, name?: string) => {
    if (!playerId && !confirm(`Scare everyone in ${code}${loud ? ' at max volume' : ''}?`)) return;
    setCoolUntil(Date.now() + 10_000);
    setNote(null);
    devCall<{ sent: number; to: string[] }>({ op: 'devScare', code, playerId, mode, loud, sound })
      .then((r) => setNote(r.sent ? `Scared ${r.to.join(', ')} (${r.sent} device${r.sent === 1 ? '' : 's'}).` : `${name ?? 'Nobody'} has no device connected.`))
      .catch((e: Error) => { setNote(e.message); setCoolUntil(0); });
  };

  // Opens the game as that seat in a new tab. The tab opens first, during the click, so popup
  // blockers allow it; it gets its address once the server hands over a token.
  const impersonate = (playerId: string) => {
    const tab = window.open('', '_blank');
    devCall<{ code: string; token: string }>({ op: 'devImpersonate', code, playerId })
      .then((r) => {
        handOffSeat(r.code, r.token);
        if (tab) tab.location.href = `${location.origin}/?room=${r.code}&seat=1`;
      })
      .catch((e: Error) => { tab?.close(); setNote(e.message); });
  };

  if (error && !room) return <section className="panel dev-room-detail"><p className="dev-error">{error}</p></section>;
  if (!room) return <section className="panel dev-room-detail muted">Loading {code}…</section>;
  const ids = seatIdentities(room.players as unknown as PublicPlayer[]);
  const left = room.deadline ? Math.max(0, Math.round((room.deadline - Date.now()) / 1000)) : null;

  return (
    <section className="panel dev-room-detail">
      <header className="dev-room-head">
        <h3><span className="dev-code">{room.code}</span> {PHASE[room.phase] ?? room.phase}
          {room.phase !== 'lobby' && <span className="muted"> · Round {room.round} of {room.maxRounds}</span>}
          {left !== null && room.phase !== 'ended' && <span className="muted"> · {left}s left</span>}
        </h3>
        <button className="btn arrest" disabled={cooling} onClick={() => scare()}>Scare everyone</button>
      </header>
      {room.winner && <p className="muted small">{room.winner === 'police' ? 'Police won' : 'Heisters won'}: {room.endReason}</p>}
      {note && <p className="dev-note">{note}</p>}
      <table className="dev-players">
        <thead><tr><th>Player</th><th>Role</th><th>Station</th><th>Status</th><th /></tr></thead>
        <tbody>
          {room.players.map((p) => {
            const id = ids[p.id] ?? SPECTATOR_IDENTITY;
            return (
              <tr key={p.id} className={p.connected ? '' : 'offline'}>
                <td>
                  <span className="dev-dot" style={{ background: id.color }} />
                  <strong>{p.name}</strong>{p.isHost && <span className="muted"> ★</span>}
                  {room.policeTurn === p.id && <span className="tag police">turn</span>}
                </td>
                <td>{p.role === 'heister' ? `${p.label ?? ''} Heister` : ROLE[p.role] ?? p.role}{p.role === 'heister' && room.phase !== 'lobby' ? ` · ${p.carried} carried` : ''}</td>
                <td>{p.station ? stationLabel(p.station) : '—'}</td>
                <td className="small">
                  {p.connected ? `online${p.devices > 1 ? ` ×${p.devices}` : ''}` : 'offline'}
                  {p.status !== 'active' && ` · ${p.status}`}{p.afk && ' · AFK'}{p.done && room.phase !== 'lobby' && room.phase !== 'ended' && ' · done'}
                </td>
                <td className="dev-actions">
                  <button className="btn small" onClick={() => impersonate(p.id)}>Impersonate</button>
                  <button className="btn small arrest" disabled={cooling} onClick={() => scare(p.id, p.name)}>Scare</button>
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
      <h3 className="dev-log-head">Log</h3>
      <ol className="dev-log">
        {[...room.log].reverse().map((l) => <li key={l.id}><span className="muted">R{l.round}</span> {l.text}</li>)}
      </ol>
    </section>
  );
}
