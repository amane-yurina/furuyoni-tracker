import {createHash,createPrivateKey,createPublicKey,generateKeyPairSync,sign} from 'node:crypto';
import {existsSync,readFileSync,rmSync,writeFileSync} from 'node:fs';
import {execFileSync} from 'node:child_process';

const packaging=process.argv[2]==='package';
function build(pub){
  const env={...process.env};
  delete env.FURUSCOPE_UPDATE_PRIVATE_KEY;
  if(pub)env.FURUSCOPE_UPDATE_PUBLIC_KEY=pub;
  execFileSync('cargo',['tauri','build',...process.argv.slice(3)],{stdio:'inherit',env});
}
if(packaging&&process.platform!=='win32'){
  build();
  process.exit(0);
}

const publicKey=key=>Buffer.from(key.export({format:'jwk'}).x,'base64url').toString('base64');
function generate(){
  const {privateKey,publicKey:pub}=generateKeyPairSync('ed25519');
  writeFileSync('update-key.pem',privateKey.export({type:'pkcs8',format:'pem'}),{flag:'wx',mode:0o600});
  console.log('FURUSCOPE_UPDATE_PUBLIC_KEY='+publicKey(pub));
  return privateKey;
}
if(process.argv[2]==='keygen'){
  generate();
}else{
  const {version}=JSON.parse(readFileSync('src-tauri/tauri.conf.json'));
  const cargo=readFileSync('src-tauri/Cargo.toml','utf8').match(/^version = "([^"]+)"/m)?.[1];
  if(!/^\d+\.\d+\.\d+$/.test(version)||cargo!==version||(!packaging&&process.argv[2]!=='artifact'&&process.env.GITHUB_REF_NAME!=='v'+version))
    throw Error('Tag, Cargo and Tauri versions must agree');
  const expected=process.env.FURUSCOPE_UPDATE_PUBLIC_KEY;
  let key;
  if(process.env.FURUSCOPE_UPDATE_PRIVATE_KEY)key=createPrivateKey(process.env.FURUSCOPE_UPDATE_PRIVATE_KEY);
  else if(!packaging||expected&&!existsSync('update-key.pem'))throw Error('Missing update signing key');
  else if(process.env.GITHUB_ACTIONS==='true'){
    console.warn('::warning::Temporary update key. Do not publish this test build.');
    key=generateKeyPairSync('ed25519').privateKey;
  }else key=existsSync('update-key.pem')?createPrivateKey(readFileSync('update-key.pem')):generate();
  const pub=publicKey(createPublicKey(key));
  if(key.asymmetricKeyType!=='ed25519'||((!packaging||expected)&&pub!==expected))
    throw Error('Update key mismatch');
  const output='src-tauri/target/release/version.json';
  rmSync(output,{force:true});
  if(packaging)build(pub);
  const bytes=readFileSync('src-tauri/target/release/furuscope.exe');
  const size=bytes.length;
  if(!size||size>150*1024*1024)throw Error('Unexpected exe size');
  const sha256=createHash('sha256').update(bytes).digest('hex');
  const message=['furuscope-windows-x64',version,size,sha256].join('\n');
  const signature=sign(null,Buffer.from(message),key).toString('base64');
  writeFileSync(output,JSON.stringify({version,size,sha256,signature})+'\n');
  console.log('Signed '+output+' for '+version);
  const env={...process.env};
  delete env.FURUSCOPE_UPDATE_PRIVATE_KEY;
  execFileSync('powershell.exe',['-NoProfile','-NonInteractive','-File','scripts/package-msix.ps1'],{stdio:'inherit',env});
}
