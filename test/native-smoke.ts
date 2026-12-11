import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {mkdtemp,mkdir,copyFile,writeFile,readFile,rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join,resolve} from 'node:path';
import {once} from 'node:events';
import {fixture,encode} from './fixture.ts';

const root=await mkdtemp(join(tmpdir(),'furuyoni-native-'));
const folder=join(root,'fixtures');
const isWindows=process.platform==='win32';
await mkdir(folder);
await copyFile('assets/Sakura.png',join(folder,'na_01_yurina_o_n_1.png'));
await writeFile(join(root,'folder.txt'),folder);
await writeFile(join(root,'settings.json'),JSON.stringify({Language:'en',Images:folder,ShareReplays:false}));
await writeFile(join(folder,'sample.reply'),encode(fixture));
const env={...process.env,FURUYONI_TRACKER_DATA:root};
if(isWindows)env.WEBVIEW2_USER_DATA_FOLDER=join(root,'webview2');
const app=spawn(resolve(process.argv[2]),['--native-smoke'],{env,stdio:'inherit'});
let timedOut=false;
const timeout=setTimeout(()=>{timedOut=true;app.kill();},90_000);
try {
  const [code,signal]=await once(app,'exit');
  assert.ok(!timedOut,'Timed out waiting for fixture deck and clipboard export');
  assert.equal(code,0,'Smoke process exited with '+(code??signal));
  assert.equal(await readFile(join(root,'smoke-result'),'utf8'),'passed');
} finally {
  clearTimeout(timeout);
  await rm(root,{recursive:true,force:true,maxRetries:5,retryDelay:500});
}
