import test from 'node:test';
import assert from 'node:assert/strict';
import {analyze} from '../core/replay.ts';
import {unpack} from '../core/msgpack.ts';
import {fixture,encode} from './fixture.ts';
import {ReplayLibrary} from '../ui/library.ts';
import {mkdtemp,mkdir,writeFile,rm} from 'node:fs/promises';
import {join} from 'node:path';
import {tmpdir} from 'node:os';
import {ReplaySharing} from '../ui/sharing.ts';
import {statistics} from '../core/statistics.ts';
import {gunzipSync} from 'node:zlib';

test('draft selection, opening player, turn and identified committed play',()=>{
  const game=analyze(encode(fixture));
  assert.equal(game.IsDraft,true);
  assert.equal(game.WentFirst,false);
  assert.equal(game.FinalTurn,12);
  assert.equal(game.Cycle,1);
  assert.deepEqual(game.Normal,['na_01_yurina_o_n_1']);
  assert.deepEqual(game.Cards,[[0,'na_01_yurina_o_n_1',0,0,1,0]]);
});
test('rejects truncated and trailing bytes',()=>{
  assert.throws(()=>unpack(encode(fixture).subarray(0,-1)));
  assert.throws(()=>unpack(Buffer.from([1,2])));
});
test('non-draft replay stays outside the library',()=>{
  assert.equal(analyze(encode({...fixture,CharaIds:[1,2]})).IsDraft,false);
});
test('response suspension, net damage, and private basic-action cover',()=>{
  const actions:any[]=[];
  function action(type:number,payload:any={},group=0,reason=0){
    actions.push({Index:actions.length,Action:{ActionType:type,Payload:[1,payload],Group:group,ActionReason:reason}});
  }
  const move=(from:number,to:number,count:number)=>action(2,{OriginZoneId:from,TargetZoneId:to,MoveCount:count,TokenType:1});
  action(206,{CardId:10,UserId:1});move(2,0,3);move(0,2,1);move(3,0,1);
  action(205,{CardId:20,UserId:2});move(3,0,1);action(206,{CardId:20,UserId:2});move(1,0,2);
  action(1,{OriginZoneId:6,TargetZoneId:5,CardIds:[20]});move(2,0,1);action(11);move(1,0,9);
  action(1,{OriginZoneId:4,TargetZoneId:5,CardIds:[10,-1]},8,3);action(5,{},8);
  const zone=(ID:number,PlayerId:number,Type:number)=>({ID,PlayerId,Type});
  const result=statistics({LocalPlayerId:1,Records:actions,InitData:{
    AllCardsData:{10:'attack',20:'response'},TokenZones:[zone(1,1,514),zone(2,2,514),zone(3,2,513)],
    CardZones:[zone(4,1,258),zone(5,1,259),zone(6,2,263)]}},[],{});
  assert.deepEqual(result.cards,[[0,'attack',3,1,1,1],[1,'response',2,0,1,0]]);
  assert.ok(result.events.some(e=>e.kind==='cover' && e.key===null));
});
test('opt-in sharing client prepares and sends the matching compressed replay once',async()=>{
  const dir=await mkdtemp(join(tmpdir(),'sharing-test-'));
  try{
    const path=join(dir,'one.reply'),bytes=encode(fixture),hash=analyze(bytes).Hash;
    await writeFile(path,bytes);
    const calls:string[]=[];
    const id='00000000-0000-0000-0000-000000000001';
    const send=async(url:any,req:any)=>{
      const route=url.split('/').slice(-2).join('/');calls.push(route);
      if(route==='auth/challenge')return Response.json({id,message:Buffer.concat([Buffer.from('furuyoni-replays-v1\n'+id+'\n'),Buffer.alloc(32)]).toString('base64')});
      if(route==='auth/verify')return Response.json({token:'session'});
      if(route==='uploads/prepare'){assert.equal(JSON.parse(req.body).files[0].sha256,hash);return Response.json({tickets:[{sha256:hash,token:'ticket'}]});}
      assert.deepEqual(gunzipSync(new Uint8Array(req.body)),bytes);return new Response('');
    };
    let jwk:string|null=null;
    const store=new Map();
    const client=new ReplaySharing(async v=>jwk=v??jwk,{getItem:k=>store.get(k)??null,setItem:(k,v)=>store.set(k,v)},send);
    const files=new Map([[hash,path]]);
    const read=async()=>Uint8Array.from(bytes).buffer;
    await client.sync(files,read);await client.sync(files,read);
    assert.deepEqual(calls,['auth/challenge','auth/verify','uploads/prepare','uploads/content']);
  }finally{await rm(dir,{recursive:true,force:true});}
});
test('library worker recovers incomplete replays and deduplicates imports',async()=>{
  const lib=new ReplayLibrary();
  const game=analyze(encode(fixture));
  assert.deepEqual((await lib.scan({watched:'0'},async()=>{throw Error('Incomplete');})).sorted,[]);
  assert.deepEqual((await lib.scan({watched:'1',imported:'2'},async()=>game)).sorted,[game]);
  assert.deepEqual((await lib.scan({imported:'2'},async()=>{throw Error('Expected cached result');})).sorted,[game]);
});
test('opponent rebuilds and multiple return actions do not inflate local cycle',()=>{
  const rebuild=(id:number)=>[1,1,3].map(type=>({Action:{PlayerId:id,ActionType:type,Group:22,ActionReason:type===1?6:0}}));
  assert.equal(analyze(encode({...fixture,Records:[...fixture.Records,...rebuild(2),...rebuild(1)]})).Cycle,2);
});
