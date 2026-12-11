import {decodeReplay} from '../core/decode.ts';
self.onmessage=async({data})=>{
  try {
    const hash=Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',data)),n=>n.toString(16).padStart(2,'0')).join('').toUpperCase();
    self.postMessage({game:decodeReplay(new Uint8Array(data),hash)});
  } catch(error){ self.postMessage({error:String(error)}); }
};
