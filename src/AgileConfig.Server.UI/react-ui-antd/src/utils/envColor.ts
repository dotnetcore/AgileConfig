/** Fixed colors of the built-in environments (light theme). */
export const ENV_COLORS: Readonly<Record<string, string>> = {
  DEV: '#0e9f9f',
  TEST: '#2f54eb',
  STAGING: '#d46b08',
  PROD: '#e5484d',
};

/**
 * Colors for custom environment names. They avoid the built-in environment hues and the
 * primary purple, and are dark enough for white text on a selected segment.
 */
export const FALLBACK_ENV_COLORS: readonly string[] = [
  '#c41d7f',
  '#5b8c00',
  '#874d00',
  '#0b7285',
  '#3d5a80',
  '#595959',
];

const normalize = (env: string) => env.trim().toUpperCase();

/** Stable non-negative string hash (djb2). */
export function hashString(value: string): number {
  let hash = 5381;
  for (let i = 0; i < value.length; i += 1) {
    hash = ((hash << 5) + hash + value.charCodeAt(i)) | 0;
  }
  return hash >>> 0;
}

/** Color of an environment; names outside the built-in four get a stable color from the fallback palette. */
export function getEnvColor(env?: string | null): string {
  const name = normalize(env ?? '');
  const fixed = ENV_COLORS[name];
  if (fixed) {
    return fixed;
  }
  return FALLBACK_ENV_COLORS[hashString(name) % FALLBACK_ENV_COLORS.length];
}

/** `#rrggbb` (or `#rgb`) with an alpha channel, as `rgba(...)`. */
export function withAlpha(hex: string, alpha: number): string {
  let value = hex.replace('#', '');
  if (value.length === 3) {
    value = value
      .split('')
      .map((c) => c + c)
      .join('');
  }
  const r = parseInt(value.slice(0, 2), 16);
  const g = parseInt(value.slice(2, 4), 16);
  const b = parseInt(value.slice(4, 6), 16);
  return `rgba(${r}, ${g}, ${b}, ${alpha})`;
}
