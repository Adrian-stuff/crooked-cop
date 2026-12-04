import { useEffect, useRef, useState } from 'react';
import { useSoundSettings } from '../game/sound';

// Plays a jump scare sent from the dev dashboard (the game function's devScare, forwarded by
// useSupabaseGame as a `cc-scare` window event): the sound, and unless it's "sound only", a red and
// black flash over everything for a moment.
//
// The sound is public/assets/sfx/jumpscare.mp3. Until that file exists, a synthesized shriek plays.
// It plays even when the game's sound is off. "Max volume" plays it at full level; otherwise at the
// game's volume setting. A web page can't change the device's own volume, or play through a muted phone.

export interface ScarePayload {
  id: string;
  sound: string;
  mode: 'flash' | 'sound';
  loud: boolean;
}

const SOUND_URL = '/assets/sfx/jumpscare.mp3';
const FLASH_MS = 1500;

export function JumpScare() {
  const [flash, setFlash] = useState<string | null>(null);
  const audio = useRef<HTMLAudioElement | null>(null);
  const missing = useRef(false);
  const settings = useSoundSettings();
  const volume = useRef(settings.volume);
  volume.current = settings.volume;

  // Load the file ahead of time so it plays without delay.
  useEffect(() => {
    const a = new Audio(SOUND_URL);
    a.preload = 'auto';
    a.addEventListener('error', () => { missing.current = true; });
    audio.current = a;
  }, []);

  useEffect(() => {
    const seen = new Set<string>(); // one scare reaches each of a player's tabs once
    const onScare = (e: Event) => {
      const s = (e as CustomEvent<ScarePayload>).detail;
      if (!s || seen.has(s.id)) return;
      seen.add(s.id);
      const level = s.loud ? 1 : Math.max(0.35, volume.current);
      const a = audio.current;
      if (a && !missing.current) {
        a.currentTime = 0;
        a.volume = level;
        a.play().catch(() => shriek(level));
      } else {
        shriek(level);
      }
      if (s.mode !== 'sound') {
        setFlash(s.id);
        setTimeout(() => setFlash((f) => (f === s.id ? null : f)), FLASH_MS);
      }
    };
    window.addEventListener('cc-scare', onScare);
    return () => window.removeEventListener('cc-scare', onScare);
  }, []);

  return flash ? <div key={flash} className="jump-scare" aria-hidden="true" /> : null;
}

// The stand-in sound: a burst of noise with a screech sliding down, about a second long.
function shriek(level: number) {
  try {
    const ctx = new AudioContext();
    const t = ctx.currentTime + 0.01;
    const out = ctx.createGain();
    out.gain.value = level;
    out.connect(ctx.destination);

    const noise = ctx.createBufferSource();
    const buf = ctx.createBuffer(1, ctx.sampleRate, ctx.sampleRate);
    const d = buf.getChannelData(0);
    for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1;
    noise.buffer = buf;
    const ng = ctx.createGain();
    ng.gain.setValueAtTime(0.9, t);
    ng.gain.exponentialRampToValueAtTime(0.001, t + 0.9);
    noise.connect(ng).connect(out);
    noise.start(t);

    for (const detune of [-30, 30]) {
      const o = ctx.createOscillator();
      o.type = 'sawtooth';
      o.detune.value = detune;
      o.frequency.setValueAtTime(1400, t);
      o.frequency.exponentialRampToValueAtTime(180, t + 1.0);
      const g = ctx.createGain();
      g.gain.setValueAtTime(0.45, t);
      g.gain.exponentialRampToValueAtTime(0.001, t + 1.1);
      o.connect(g).connect(out);
      o.start(t);
      o.stop(t + 1.15);
    }
    setTimeout(() => ctx.close(), 1500);
  } catch {
    /* no audio on this device */
  }
}
