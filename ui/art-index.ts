import names from '../data/card-names.json' with {type:'json'};

const catalog=names as Record<string,string[]>;
const uniqueTitles=new Map<string,string|null>();
for(const [key,labels] of Object.entries(catalog)){
  for(const title of new Set(labels.filter(Boolean).map(s=>s.normalize('NFKC').toLowerCase()))){
    uniqueTitles.set(title,uniqueTitles.has(title)?null:key);
  }
}
const slots=(k:string)=>k.slice(3).replace(/_s\d+(?:_\d+)?$/,'');
const keyFor=(path:string)=>{
  const stem=path.split(/[\\/]/).pop()!.replace(/\.[^.]+$/,'').normalize('NFKC').toLowerCase().replace(/[.-]/g,'_');
  if(stem==='na_01_yurina_o_n_5_s9_5')return 'na_01_yurina_o_n_5_s9_2';
  return uniqueTitles.get(path.split(/[\\/]/).pop()!.replace(/\.[^.]+$/,'').normalize('NFKC').toLowerCase())??stem;
};
export function indexArt(paths:string[]){
const found=new Map(paths.map(path=>[keyFor(path),path]));
    const editions=new Map<string,string>(), originals=new Set(found.keys());
    for(const [key,title] of Object.entries(catalog)){
      if(found.has(key)||!title[1])continue;
      const candidates=[...originals].filter(k=>catalog[k]?.[0]===title[0]&&catalog[k]?.[1]===title[1]&&
        (slots(k)===slots(key)||(k.slice(0,2)!==key.slice(0,2)&&slots(k).replace(/_\d+$/,'')===slots(key).replace(/_\d+$/,''))));
      const source=candidates.sort((a,b)=>Number(slots(b)===slots(key))-Number(slots(a)===slots(key)) ||
        Number(b.slice(0,2)===key.slice(0,2))-Number(a.slice(0,2)===key.slice(0,2)) || a.length-b.length || a.localeCompare(b))[0];
      if(source){found.set(key,found.get(source)!);editions.set(key,source);}
    }
return {paths:Object.fromEntries(found),editions:Object.fromEntries(editions)};
}
