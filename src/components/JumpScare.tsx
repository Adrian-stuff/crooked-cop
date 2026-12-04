import { useEffect, useRef, useState } from 'react';
import { isScareSound, SCARE_SOUNDS } from '../../shared/scareSounds';
import { useSoundSettings } from '../game/sound';

// Plays a jump scare sent from the dev dashboard (the game function's devScare, forwarded by
// useSupabaseGame as a `cc-scare` window event): the sound, and unless it's "sound only", a red and
// black flash over everything for a moment.
//
// A synthesized shriek covers older events and clips the browser could not play.
// It plays even when the game's sound is off. "Max volume" plays it at full level; otherwise at the
// game's volume setting. A web page can't change the device's own volume, or play through a muted phone.

export interface ScarePayload {
  id: string;
  sound: string;
  mode: 'flash' | 'sound';
  loud: boolean;
}

const FLASH_MS = 1500;

export function JumpScare() {
  const [flash, setFlash] = useState<string | null>(null);
  const settings = useSoundSettings();
  const volume = useRef(settings.volume);
  volume.current = settings.volume;

  useEffect(() => {
    const clips = new Map(SCARE_SOUNDS.map(({ id }) => {
      const audio = new Audio(`/assets/sfx/${id}.mp3`);
      audio.preload = 'auto';
      return [id, audio];
    }));
    const seen = new Set<string>(); // one scare reaches each of a player's tabs once
    let active: HTMLAudioElement | undefined;
    let lastId: string | undefined;
    let flashTimeout: ReturnType<typeof setTimeout> | undefined;
    const onScare = (e: Event) => {
      const s = (e as CustomEvent<ScarePayload>).detail;
      if (!s || seen.has(s.id)) return;
      seen.add(s.id);
      lastId = s.id;
      const level = s.loud ? 1 : Math.max(0.35, volume.current);
      active?.pause();
      active = isScareSound(s.sound) ? clips.get(s.sound) : undefined;
      if (active && !active.error) {
        active.currentTime = 0;
        active.volume = level;
        active.play().catch(() => {
          if (lastId === s.id) shriek(level);
        });
      } else {
        shriek(level);
      }
      if (s.mode !== 'sound') {
        setFlash(s.id);
        clearTimeout(flashTimeout);
        flashTimeout = setTimeout(() => setFlash(null), FLASH_MS);
      }
    };
    window.addEventListener('cc-scare', onScare);
    return () => {
      window.removeEventListener('cc-scare', onScare);
      clearTimeout(flashTimeout);
      lastId = undefined;
      active?.pause();
    };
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
