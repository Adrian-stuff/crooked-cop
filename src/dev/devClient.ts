import { createClient, type SupabaseClient } from '@supabase/supabase-js';
import { SUPABASE_KEY, SUPABASE_URL } from '../net/config';

// The dev dashboard's own Supabase client. Unlike the game's (src/net/supabase.ts), it keeps your
// sign-in between visits, under its own storage key. Only the dashboard's chunk loads this file.
let client: SupabaseClient | null = null;
export function devSb(): SupabaseClient {
  client ??= createClient(SUPABASE_URL, SUPABASE_KEY, {
    auth: { persistSession: true, storageKey: 'crooked-cop-dev-auth', detectSessionInUrl: true },
  });
  return client;
}

// A dev request to the game function. functions.invoke sends your sign-in token, which the function
// checks against DEV_ADMIN_USER_ID before doing anything.
export async function devCall<T>(body: Record<string, unknown>): Promise<T> {
  const { data, error } = await devSb().functions.invoke('game', { body });
  if (error) {
    const ctx = (error as { context?: Response }).context;
    let message = 'Could not reach the game server.';
    try {
      const parsed = ctx ? await ctx.json() : null;
      if (parsed?.error) message = parsed.error;
    } catch {
      /* not JSON */
    }
    throw new Error(message);
  }
  return data as T;
}
