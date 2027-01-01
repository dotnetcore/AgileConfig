import {
  ENV_COLORS,
  FALLBACK_ENV_COLORS,
  FALLBACK_ENV_COLORS_DARK,
  getEnvColor,
  withAlpha,
} from './envColor';

describe('getEnvColor', () => {
  it('uses the fixed colors of the built-in environments', () => {
    expect(getEnvColor('DEV')).toBe('#0e9f9f');
    expect(getEnvColor('TEST')).toBe('#2f54eb');
    expect(getEnvColor('STAGING')).toBe('#d46b08');
    expect(getEnvColor('PROD')).toBe('#e5484d');
  });

  it('ignores case and surrounding spaces', () => {
    expect(getEnvColor(' prod ')).toBe(ENV_COLORS.PROD);
  });

  it('gives a custom environment a stable fallback color', () => {
    const color = getEnvColor('UAT');
    expect(FALLBACK_ENV_COLORS).toContain(color);
    expect(getEnvColor('uat')).toBe(color);
    expect(Object.values(ENV_COLORS)).not.toContain(color);
  });

  it('spreads custom environments over the fallback palette', () => {
    const names = ['UAT', 'QA', 'PRE', 'GRAY', 'DEMO', 'SANDBOX', 'PERF', 'DR'];
    const colors = new Set(names.map((name) => getEnvColor(name)));
    expect(colors.size).toBeGreaterThan(1);
  });

  it('handles an empty name', () => {
    expect(FALLBACK_ENV_COLORS).toContain(getEnvColor(undefined));
  });

  it('uses the dark palette on the dark theme', () => {
    expect(getEnvColor('DEV', true)).toBe('#2bc4c4');
    expect(getEnvColor('TEST', true)).toBe('#7090ff');
    expect(getEnvColor('STAGING', true)).toBe('#f0943a');
    expect(getEnvColor('prod', true)).toBe('#ff6b6f');
    const light = FALLBACK_ENV_COLORS.indexOf(getEnvColor('UAT'));
    expect(getEnvColor('UAT', true)).toBe(FALLBACK_ENV_COLORS_DARK[light]);
  });
});

describe('withAlpha', () => {
  it('converts a hex color to rgba', () => {
    expect(withAlpha('#e5484d', 0.12)).toBe('rgba(229, 72, 77, 0.12)');
    expect(withAlpha('#fff', 1)).toBe('rgba(255, 255, 255, 1)');
  });
});
