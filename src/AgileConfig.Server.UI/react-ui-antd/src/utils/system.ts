export function setSysInfo(appver:string, envList:string[], dbProvider?: string) {
    localStorage.setItem('appver', appver);
    const json = JSON.stringify(envList);
    localStorage.setItem('envList', json);
    if (dbProvider) {
      localStorage.setItem('dbProvider', dbProvider);
    } else {
      localStorage.removeItem('dbProvider');
    }
  }
  /** Lowercase `db:provider` of the management node (e.g. `sqlite`), or '' when unknown. */
  export function getDbProvider(): string {
    return (localStorage.getItem('dbProvider') || '').toLowerCase();
  }
  export function getAppVer():string {
    let ver = localStorage.getItem('appver');
    return ver ? ver: '';
  }
  export function getEnvList():string[] {
    let envListJson = localStorage.getItem('envList');
    if (envListJson) {
      return JSON.parse(envListJson);
    }
    return [];
  }

export const GITHUB_URL = 'https://github.com/dotnetcore/AgileConfig';

/** Shows the assembly version (`2.0.0.0`) as `v2.0.0`; a non-zero revision is kept. */
export function formatAppVersion(ver?: string | null): string {
  const parts = (ver || '').trim().replace(/^v/i, '').split('.').filter(Boolean);
  if (!parts.length) {
    return '';
  }
  if (parts.length === 4 && parts[3] === '0') {
    parts.pop();
  }
  return `v${parts.join('.')}`;
}
