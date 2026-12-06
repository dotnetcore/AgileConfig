import { shortHash } from './shortHash';

describe('shortHash', () => {
  it('keeps the first seven characters by default', () => {
    expect(shortHash('a3f9c2e7d41b0c88')).toBe('a3f9c2e');
  });

  it('honours a custom length and short values', () => {
    expect(shortHash('a3f9c2e7d41b', 4)).toBe('a3f9');
    expect(shortHash('abc')).toBe('abc');
  });

  it('returns an empty string for a missing hash', () => {
    expect(shortHash(undefined)).toBe('');
    expect(shortHash(null)).toBe('');
    expect(shortHash('')).toBe('');
  });
});
