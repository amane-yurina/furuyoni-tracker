import {createHash} from 'node:crypto';
import {decodeReplay} from './decode.ts';
export type {Game} from './decode.ts';
export function analyze(bytes:Uint8Array){return decodeReplay(bytes,createHash('sha256').update(bytes).digest('hex').toUpperCase());}
