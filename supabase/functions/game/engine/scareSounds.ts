// GENERATED from shared/scareSounds.ts by scripts/sync-function.mjs. Edit the original.
export const SCARE_SOUNDS = [
  { id: 'mama-rene-baterbonia', label: 'Mama Rene Baterbonia' },
  { id: 'loud-asf-enrique', label: 'Loud ASF Enrique' },
  { id: 'moaning-earrape-made-with-voicemod', label: 'Moaning (Voicemod)' },
] as const;

export type ScareSound = typeof SCARE_SOUNDS[number]['id'];

export function isScareSound(value: unknown): value is ScareSound {
  return SCARE_SOUNDS.some(({ id }) => id === value);
}
