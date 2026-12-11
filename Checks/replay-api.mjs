// Run against a disposable local Supabase project with the migration and function installed.
import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { gzipSync } from "node:zlib";
import { validateReplay, boundedBytes } from "../supabase/functions/replays/format.ts";

// A minimal MessagePack replay with two players and a single state record.
const string = s => [0xa0+s.length,...Buffer.from(s)];
const raw = Uint8Array.from([0x85,...string("LocalPlayerId"),1,...string("Time"),1,...string("Result"),0xc3,
  ...string("InitData"),0x81,...string("PlayersData"),0x92,
  0x81,...string("ID"),1,0x81,...string("ID"),2,...string("Records"),0x91,
  0x83,...string("Index"),0,...string("Action"),0xc0,...string("GameState"),0x80]);
validateReplay(raw);
assert.throws(()=>validateReplay(raw.subarray(0,raw.length-1)));
assert.throws(()=>validateReplay(new Uint8Array([...raw,0])));
const gzip = gzipSync(raw);
const unpack = () => new Blob([gzip]).stream().pipeThrough(new DecompressionStream("gzip"));
assert.deepEqual(await boundedBytes(unpack(),raw.length),raw);
await assert.rejects(boundedBytes(unpack(),raw.length-1),RangeError);
console.log("PASS MessagePack structure, truncation, trailing data and gzip bounds");
if (!process.argv.includes("--local-api")) process.exit(0);

const apiKey = process.env.FURUYONI_SUPABASE_PUBLISHABLE_KEY;
assert.ok(apiKey,"Set the local project's publishable key");
const base = "http://127.0.0.1:54321/functions/v1/replays/";
function post(path,body,bearer) {
  const binary = body instanceof Uint8Array;
  const headers = {apikey:apiKey,"Content-Type":binary?"application/octet-stream":"application/json"};
  if (bearer) headers.Authorization = "Bearer "+bearer;
  return fetch(base+path,{method:"POST",headers,body:binary?body:JSON.stringify(body)});
}
async function ok(response) {
  assert.equal(response.status,200);
  return response.json();
}
const keys = await crypto.subtle.generateKey({name:"ECDSA",namedCurve:"P-256"},true,["sign","verify"]);
const spki = Buffer.from(await crypto.subtle.exportKey("spki",keys.publicKey)).toString("base64");
async function credentials() {
  const {id,message} = await ok(await post("auth/challenge",{spki}));
  const signature = await crypto.subtle.sign({name:"ECDSA",hash:"SHA-256"},keys.privateKey,Buffer.from(message,"base64"));
  return {id,signature:Buffer.from(signature).toString("base64")};
}
const [a,b] = await Promise.all([credentials(),credentials()]);
assert.equal((await post("auth/verify",{...a,signature:Buffer.alloc(64).toString("base64")})).status,401);
const [first,second] = await Promise.all([a,b].map(async proof=>ok(await post("auth/verify",proof))));
assert.equal(first.account,second.account);
assert.equal((await post("auth/verify",a)).status,401);
const metadata = {sha256:createHash("sha256").update(raw).digest("hex"),originalSize:raw.length,gzipSize:gzip.length};
assert.equal((await post("uploads/prepare",metadata)).status,401);
const results = await Promise.all([1,2].map(()=>post("uploads/prepare",metadata,first.token)));
assert.deepEqual(results.map(r=>r.status).sort(),[200,409]);
assert.ok(Number(results.find(r=>r.status===409).headers.get("Retry-After"))>0);
const ticket = await results.find(r=>r.ok).json();
assert.equal((await post("uploads/content",gzip,ticket.token)).status,200);
assert.equal((await post("uploads/content",gzip,ticket.token)).status,401);
assert.equal((await ok(await post("uploads/prepare",metadata,second.token))).alreadyStored,true);
const invalid = {...metadata,sha256:"0".repeat(64)};
const bad = await ok(await post("uploads/prepare",invalid,first.token));
assert.equal((await post("uploads/content",gzip,bad.token)).status,422);
assert.ok((await ok(await post("uploads/prepare",invalid,first.token))).token);
const files = Array.from({length:101}, (_,i)=>({...metadata,
  sha256:createHash("sha256").update("batch-"+i).digest("hex")}));
const prepare = entries => post("uploads/prepare",{files:entries},first.token);
assert.equal((await prepare(files)).status,400);
assert.equal((await prepare([files[0],files[0]])).status,400);
const prefix = await ok(await prepare([files[0],metadata,files[1]]));
assert.deepEqual(prefix.tickets.map(t=>t.sha256),[files[0].sha256]);
assert.equal(prefix.duplicateHash,metadata.sha256);
const full = await ok(await prepare(files.slice(1)));
assert.deepEqual(full.tickets.map(t=>t.sha256),files.slice(1).map(f=>f.sha256));
const partial = await ok(await prepare([{...metadata,sha256:"f".repeat(64)},files[0],metadata]));
assert.equal(partial.tickets.length,1);
assert.ok(partial.retrySeconds>0);
assert.equal(partial.duplicateHash,null);
let limited;
for (let i=0;i<21;i++) {
  limited=await prepare([metadata]);
  if (limited.status===429) break;
  assert.equal(limited.status,200);
}
assert.equal(limited.status,429);
assert.ok(Number(limited.headers.get("Retry-After"))>0);
console.log("PASS login, concurrent registration, nonce reuse, one-time upload, retry and validation rollback");
