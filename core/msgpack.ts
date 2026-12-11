// The game uses both string field names and numeric card IDs as map keys.
export function unpack(bytes: Uint8Array): any {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const decoder = new TextDecoder();
  let pos = 0;
  function take(n: number) {
    if (n > bytes.length - pos) throw new Error("Truncated MessagePack");
    const start = pos;
    pos += n;
    return start;
  }
  function uint(width: number) {
    const index = take(width);
    if (width === 1) return view.getUint8(index);
    if (width === 2) return view.getUint16(index);
    return view.getUint32(index);
  }
  function read(depth: number): any {
    if (depth > 100) throw new Error("Invalid nesting");
    const tag = uint(1);
    const string = (n: number) => decoder.decode(bytes.subarray(take(n), pos));
    function container(n: number, map: boolean) {
      if (n > bytes.length - pos) throw new Error("Invalid container size");
      if (!map) return Array.from({length:n}, () => read(depth+1));
      const result = Object.create(null);
      for (let i=0;i<n;i++) {
        const key = read(depth+1);
        if (!['number','bigint','string'].includes(typeof key)) throw new Error("Invalid map key");
        result[key] = read(depth+1);
      }
      return result;
    }
    if (tag<128) return tag;
    if (tag<144) return container(tag-128,true);
    if (tag<160) return container(tag-144,false);
    if (tag<192) return string(tag-160);
    if (tag>=224) return tag-256;
    switch(tag) {
      case 192:return null;
      case 194:return false;
      case 195:return true;
      case 202:return view.getFloat32(take(4));
      case 203:return view.getFloat64(take(8));
      case 204:case 205:case 206:return uint(2**(tag-204));
      case 207:case 211:{
        const n=tag===207?view.getBigUint64(take(8)):view.getBigInt64(take(8));
        return n<=Number.MAX_SAFE_INTEGER && n>=Number.MIN_SAFE_INTEGER ? Number(n) : n;
      }
      case 208:return view.getInt8(take(1));
      case 209:return view.getInt16(take(2));
      case 210:return view.getInt32(take(4));
      case 217:case 218:case 219:return string(uint(2**(tag-217)));
      case 220:case 221:return container(uint(2**(tag-219)),false);
      case 222:case 223:return container(uint(2**(tag-221)),true);
      case 196:case 197:case 198:{const n=uint(2**(tag-196));return bytes.subarray(take(n),pos);}
      case 199:case 200:case 201:{const n=uint(2**(tag-199));take(n+1);return null;}
      case 212:case 213:case 214:case 215:case 216:take(1+2**(tag-212));return null;
      default:throw new Error("Unsupported MessagePack tag "+tag);
    }
  }
  const value=read(0);
  if(pos!==bytes.length) throw new Error("Trailing replay bytes");
  return value;
}
