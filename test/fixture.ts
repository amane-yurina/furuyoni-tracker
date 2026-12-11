// Small MessagePack writer for synthetic fixtures; production reads MessagePack only.
export function encode(x:any):Buffer{
  if(x==null)return Buffer.from([192]);
  if(typeof x==='boolean')return Buffer.from([x?195:194]);
  if(typeof x==='number'){const b=Buffer.alloc(5);b[0]=210;b.writeInt32BE(x,1);return b;}
  if(typeof x==='string'){const b=Buffer.from(x);return Buffer.concat([Buffer.from([217,b.length]),b]);}
  const array=Array.isArray(x),items=array?x:Object.entries(x).flatMap(([k,v])=>[k,v]);
  const header=Buffer.alloc(3);header[0]=array?220:222;header.writeUInt16BE(array?x.length:Object.keys(x).length,1);
  return Buffer.concat([header,...items.map(encode)]);
}
export const fixture={
  Time:1800000000,LocalPlayerId:1,Result:true,CharaIds:[1,2,3],OpponentCharaIds:[4,5,6],
  InitData:{PlayersData:[{ID:1,CharaIds:[1,2]},{ID:2,CharaIds:[4,6]}],SelectedCards:[10],
    AllCardsData:{10:'na_01_yurina_o_n_1',20:'na_04_tokoyo_o_n_1'},
    CardZones:[{ID:1,Type:257,PlayerId:1,Cards:[10]},{ID:2,Type:257,PlayerId:2,Cards:[20]}],TokenZones:[]},
  Records:[{GameState:{BoardStatus:{Turn:1,TurnPlayer:2},CardsStatus:[{ID:10,OwnerId:1,Zone:1,MainType:1}]}},
    {Action:{ActionType:206,PlayerId:1,Group:1,Payload:[1,{CardId:10,UserId:1}]}},
    {GameState:{BoardStatus:{Turn:12,TurnPlayer:1}}}]
};
