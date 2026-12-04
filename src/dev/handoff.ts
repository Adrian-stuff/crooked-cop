// Impersonation opens the game in a new tab as that seat. The token goes across through
// localStorage (same site, read once and deleted at once, and only within a minute) rather than in
// the address, so it never lands in browser history or a server log.
const HANDOFF_KEY = 'crooked-cop-dev-handoff';

export function handOffSeat(code: string, token: string) {
  localStorage.setItem(HANDOFF_KEY, JSON.stringify({ code, token, at: Date.now() }));
}

export function takeHandoff(): { code: string; token: string } | null {
  try {
    const raw = localStorage.getItem(HANDOFF_KEY);
    if (!raw) return null;
    localStorage.removeItem(HANDOFF_KEY);
    const h = JSON.parse(raw);
    return Date.now() - h.at < 60_000 && typeof h.code === 'string' && typeof h.token === 'string' ? { code: h.code, token: h.token } : null;
  } catch {
    return null;
  }
}
