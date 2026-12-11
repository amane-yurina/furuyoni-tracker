import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {mkdtemp,mkdir,copyFile,writeFile,rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join,resolve} from 'node:path';
import {setTimeout as delay} from 'node:timers/promises';
import {fixture,encode} from './fixture.ts';

const root=await mkdtemp(join(tmpdir(),'furuyoni-native-'));
const folder=join(root,'fixtures');
const isWindows=process.platform==='win32';
await mkdir(folder);
await copyFile('assets/Sakura.png',join(folder,'na_01_yurina_o_n_1.png'));
await writeFile(join(root,'folder.txt'),folder);
await writeFile(join(root,'settings.json'),JSON.stringify({Language:'en',Images:folder,ShareReplays:false}));
await writeFile(join(folder,'sample.reply'),encode(fixture));
const app=spawn(resolve(process.argv[2]),[],{env:{...process.env,FURUYONI_TRACKER_DATA:root,WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS:'--remote-debugging-port=19221'},stdio:'inherit'});
const closed=new Promise(resolve=>app.on('exit',resolve));
try{
  if(isWindows){
    let url:string|undefined;
    for(let i=0;i<120&&!url;i++){
      assert.equal(app.exitCode,null,'App exited during startup');
      try{const targets=await (await fetch('http://localhost:19221/json/list')).json();url=targets.find(t=>t.type==='page')?.webSocketDebuggerUrl;}catch{}
      if(!url)await delay(500);
    }
    assert.ok(url,'WebView2 debugging endpoint unavailable');
    const socket=new WebSocket(url);
    await new Promise((ok,fail)=>{socket.onopen=ok;socket.onerror=fail;});
    let id=0;
    async function evaluate(expression:string){
      const request=++id;
      const result=new Promise((ok,fail)=>{socket.onmessage=e=>{
        const msg=JSON.parse(e.data);if(msg.id!==request)return;
        if(msg.error||msg.result.exceptionDetails)fail(Error(JSON.stringify(msg)));else ok(msg.result.result.value);
      };});
      socket.send(JSON.stringify({id:request,method:'Runtime.evaluate',params:{expression,awaitPromise:true,returnByValue:true}}));
      return result;
    }
    try{
      let rendered=false;
      for(let i=0;i<60&&!rendered;i++){rendered=Boolean(await evaluate("!!document.querySelector('.deckhead .link')"));if(!rendered)await delay(500);}
      assert.ok(rendered,'Fixture decks did not render');
      await evaluate("document.querySelector('.deckhead .link').click()");
      await evaluate("document.querySelector('.actions button').click()");
      let copied=false;
      for(let i=0;i<30&&!copied;i++){await delay(500);copied=Boolean(await evaluate("!document.querySelector('.actions')"));}
      assert.ok(copied,'JPEG clipboard export did not finish');
    }finally{socket.close();}
  }else{
    await delay(8000);
    assert.equal(app.exitCode,null,'Packaged app exited during startup');
  }
}finally{app.kill();await closed;await rm(root,{recursive:true,force:true,maxRetries:5,retryDelay:500});}

