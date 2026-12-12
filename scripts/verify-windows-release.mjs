import {createHash} from 'node:crypto';
import {readFileSync} from 'node:fs';

import {pathToFileURL} from 'node:url';
const release = process.argv[2] ? pathToFileURL(process.argv[2] + '/') : new URL('../src-tauri/target/release/', import.meta.url);
const {version} = JSON.parse(readFileSync(new URL('../src-tauri/tauri.conf.json', import.meta.url), 'utf8'));
const manifest = JSON.parse(readFileSync(new URL('version.json', release), 'utf8'));
const exe = readFileSync(new URL('furuscope.exe', release));
const hash = createHash('sha256').update(exe).digest('hex');
const ci = process.env.GITHUB_ACTIONS === 'true' || process.env.CI === 'true';
if ((ci && 'signature' in manifest) || manifest.version !== version ||
    manifest.size !== exe.length || manifest.sha256 !== hash) {
  throw new Error('Windows release files are out of sync. Run npm run package first.');
}
console.log(version);
