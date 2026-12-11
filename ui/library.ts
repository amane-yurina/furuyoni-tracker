import type {Game} from '../core/decode.ts';
export class ReplayLibrary {
  private cache=new Map<string,{stamp:string,game:Game}>();
  async scan(files:Record<string,string>,load:(path:string)=>Promise<Game>){
    const cache=this.cache;
    const sources=new Map<string,string>();
    const matches=new Map<string,Game>();
    for(const [path,stamp] of Object.entries(files)){
      try{
        if(cache.get(path)?.stamp!==stamp)cache.set(path,{stamp,game:await load(path)});
        const {game}=cache.get(path)!;
        if(game.IsDraft){sources.set(game.Hash,path);matches.set(game.Hash,game);}
      }catch{cache.delete(path);}
    }
    for(const path of cache.keys())if(!(path in files))cache.delete(path);
    const sorted=[...matches.values()].sort((a,b)=>b.Time-a.Time||a.Hash.localeCompare(b.Hash));
    return {sorted,sources};
  }
}
