import assert from 'node:assert/strict';
import {readFileSync,readdirSync} from 'node:fs';
import {join} from 'node:path';
import reference from './reference.json' with {type:'json'};
import {analyze} from '../core/replay.ts';
const folder=process.argv[2];
if(!folder)throw Error('Pass the original sample directory');
const remaining=new Map(reference.map(r=>[r.Hash,r]));
for(const name of readdirSync(folder).filter(n=>n.endsWith('.reply'))){
  const actual=analyze(readFileSync(join(folder,name)));
  const expected=remaining.get(actual.Hash);
  if(!expected)continue;
  for(const key of Object.keys(expected))assert.deepEqual(actual[key],expected[key],name+' '+key);
  remaining.delete(actual.Hash);
}
assert.equal(remaining.size,0,'missing reference replays');
console.log('Matched '+reference.length+' reference replays');
