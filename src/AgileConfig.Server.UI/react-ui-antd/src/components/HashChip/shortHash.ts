/** First `length` characters of a hash; content hashes are shown like short git commit ids. */
export function shortHash(value: string | undefined | null, length = 7): string {
  return value ? value.slice(0, length) : '';
}
