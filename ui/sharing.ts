const base='https://oetkwidflirrastvqups.supabase.co/functions/v1/replays/';
const apikey='sb_publishable_TuICqpthWFZbt3EcPL2JXA_fVrgGaug';
const b64=(data:ArrayBuffer)=>btoa(String.fromCharCode(...new Uint8Array(data)));
export class ReplaySharing {
  private active?:AbortController;
  private done=new Set<string>();
  private key:(value?:string)=>Promise<string|null>;
  private send:typeof fetch;
  private retry:Storage;
  constructor(key:(value?:string)=>Promise<string|null>,retry:Storage,send=fetch){this.key=key;this.retry=retry;this.send=send;}
  pause(){this.active?.abort();}
  async sync(files:Map<string,string>,read:(p:string)=>Promise<ArrayBuffer>){
    const pending=[...files].filter(([hash])=>!this.done.has(hash));
    if(!pending.length||this.active||Number(this.retry.getItem('retryAt'))>Date.now())return;
    const control=this.active=new AbortController();
    const backoff=(seconds:number)=>this.retry.setItem('retryAt',String(Date.now()+1000*Math.max(30,seconds||0)));
    const post=async(route:string,body:any,token?:string)=>{
      const binary=body instanceof ArrayBuffer;
      const res=await this.send(base+route,{method:'POST',signal:control.signal,headers:{apikey,'Content-Type':binary?'application/octet-stream':'application/json',...(token?{Authorization:'Bearer '+token}:{})},body:binary?body:JSON.stringify(body)});
      if(!res.ok){backoff(Number(res.headers.get('Retry-After')));throw Error('Upload '+res.status);}return res;
    };
    try{
      const algorithm={name:'ECDSA',namedCurve:'P-256'};
      let saved=await this.key();
      if(!saved){const pair=await crypto.subtle.generateKey(algorithm,true,['sign','verify']);saved=await this.key(JSON.stringify(await crypto.subtle.exportKey('jwk',pair.privateKey)));}
      const jwk=JSON.parse(saved!);
      const privateKey=await crypto.subtle.importKey('jwk',jwk,algorithm,false,['sign']);
      const pub=await crypto.subtle.importKey('jwk',{kty:jwk.kty,crv:jwk.crv,x:jwk.x,y:jwk.y},algorithm,true,['verify']);
      const spki=b64(await crypto.subtle.exportKey('spki',pub));
      const {id,message}=await (await post('auth/challenge',{spki})).json();
      const msg=atob(message),prefix='furuyoni-replays-v1\n'+id+'\n';
      if(!msg.startsWith(prefix)||msg.length!==prefix.length+32)throw Error('Invalid challenge');
      const signature=b64(await crypto.subtle.sign({name:'ECDSA',hash:'SHA-256'},privateKey,Uint8Array.from(msg,c=>c.charCodeAt(0))));
      const {token}=await (await post('auth/verify',{id,signature})).json();
      for(const [sha256,path] of pending){
        const bytes=await read(path);
        if(bytes.byteLength>8*1024*1024){this.done.add(sha256);continue;}
        const digest=await crypto.subtle.digest('SHA-256',bytes);
        if(Array.from(new Uint8Array(digest),n=>n.toString(16).padStart(2,'0')).join('').toUpperCase()!==sha256)continue;
        const gzip=await new Response(new Blob([bytes]).stream().pipeThrough(new CompressionStream('gzip'))).arrayBuffer();
        if(gzip.byteLength>256*1024){this.done.add(sha256);continue;}
        const prep=await (await post('uploads/prepare',{files:[{sha256,originalSize:bytes.byteLength,gzipSize:gzip.byteLength}]},token)).json();
        if(prep.retrySeconds){backoff(prep.retrySeconds);break;}
        if(prep.duplicateHash?.toUpperCase()===sha256){
          // A stored replay marks the end of the newest-first upload batch.
          for(const [hash] of pending)this.done.add(hash);
          break;
        }
        const ticket=prep.tickets?.[0];
        if(ticket?.sha256?.toUpperCase()!==sha256)throw Error('Unexpected ticket');
        await post('uploads/content',gzip,ticket.token);this.done.add(sha256);
      }
    }catch{if(!control.signal.aborted && Number(this.retry.getItem('retryAt'))<=Date.now())backoff(30);}
    finally{this.active=undefined;}
  }
}

