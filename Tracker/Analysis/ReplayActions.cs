using System.IO;

namespace Furuyoni;

internal sealed record ReplayZone(long Owner, long Type);
internal sealed class RecordedAction
{
    public long Index, Type, Reason, Group, Player, User, Owner, Card, DataId, Source, Attack, Effect;
    public long Origin, Destination, Count, Token, DamageReason;
    public long[] Cards = [];
}

internal sealed class ReplayActions
{
    public long LocalPlayer, Version = -1;
    public Dictionary<long,string> Names { get; } = [];
    public Dictionary<long,long> Owners { get; } = [];
    public Dictionary<long,ReplayZone> CardZones { get; } = [];
    public Dictionary<long,ReplayZone> TokenZones { get; } = [];
    public List<RecordedAction> Actions { get; } = [];

    public static ReplayActions Read(byte[] bytes)
    {
        var log = new ReplayActions();
        var r = new MessageReader(bytes);
        bool needInitialState = true;
        void Array(Action item)
        {
            if (r.Nil()) return;
            int n = r.ArrayCount();
            for (int i=0;i<n;i++) item();
        }
        long[] Ids()
        {
            var ids = new List<long>();
            Array(()=>ids.Add(r.Integer()));
            return ids.ToArray();
        }
        void Zone(Dictionary<long,ReplayZone> zones)
        {
            long id=0, owner=0, type=0;
            r.Map(k=>{
                switch(k)
                {
                    case "ID": id=r.Integer(); break;
                    case "PlayerId": owner=r.Integer(); break;
                    case "Type": type=r.Integer(); break;
                    default: r.Skip(); break;
                }
            });
            zones[id] = new(owner,type);
        }
        void Payload(RecordedAction a)
        {
            if (r.Nil()) return;
            int count = r.ArrayCount();
            if (count==0) return;
            long tag = r.Integer();
            for (int i=1;i<count;i++)
            {
                if (i!=1 || tag is not (1 or 2 or 4 or 15 or 16 or 20 or 22)) { r.Skip(); continue; }
                if (r.Nil()) continue;
                r.Map(k=>{
                    switch(k)
                    {
                        case "UserId": a.User=r.Integer(); break;
                        case "OwnerId": case "PlayerId": a.Owner=r.Integer(); break;
                        case "CardId": a.Card=r.Integer(); break;
                        case "CardDataId": a.DataId=r.Integer(); break;
                        case "DamageSource": case "SourceCardId": a.Source=r.Integer(); break;
                        case "DamageReason": a.DamageReason=r.Integer(); break;
                        case "AttackId": a.Attack=r.Integer(); break;
                        case "EffectId": a.Effect=r.Integer(); break;
                        case "OriginZoneId": a.Origin=r.Integer(); break;
                        case "TargetZoneId": a.Destination=r.Integer(); break;
                        case "TokenType": a.Token=r.Integer(); break;
                        case "MoveCount": a.Count=r.Integer(); break;
                        case "CardIds": a.Cards=Ids(); break;
                        default: r.Skip(); break;
                    }
                });
            }
        }
        void Record()
        {
            var a = new RecordedAction();
            bool hasAction = false;
            r.Map(k=>{
                switch(k)
                {
                    case "Index": a.Index=r.Integer(); break;
                    case "Action":
                        if (r.Nil()) break;
                        hasAction=true;
                        r.Map(field=>{
                            switch(field)
                            {
                                case "ActionType": a.Type=r.Integer(); break;
                                case "ActionReason": a.Reason=r.Integer(); break;
                                case "Group": a.Group=r.Integer(); break;
                                case "PlayerId": a.Player=r.Integer(); break;
                                case "Payload": Payload(a); break;
                                default: r.Skip(); break;
                            }
                        });
                        break;
                    case "GameState" when needInitialState:
                        if (r.Nil()) break;
                        r.Map(field=>{
                            if (field!="CardsStatus") { r.Skip(); return; }
                            Array(()=>{
                                long id=0, owner=0;
                                r.Map(s=>{
                                    if (s=="ID") id=r.Integer();
                                    else if (s=="OwnerId") owner=r.Integer();
                                    else r.Skip();
                                });
                                log.Owners[id]=owner;
                            });
                            needInitialState=false;
                        });
                        break;
                    default: r.Skip(); break;
                }
            });
            if (hasAction) log.Actions.Add(a);
        }
        r.Map(k=>{
            switch(k)
            {
                case "LocalPlayerId": log.LocalPlayer=r.Integer(); break;
                case "MatchSetting":
                    if (!r.Nil()) r.Map(s=>{ if (s=="Version") log.Version=r.Integer(); else r.Skip(); });
                    break;
                case "InitData":
                    if (!r.Nil()) r.Map(s=>{
                        switch(s)
                        {
                            case "CardZones": Array(()=>Zone(log.CardZones)); break;
                            case "TokenZones": Array(()=>Zone(log.TokenZones)); break;
                            case "AllCardsData":
                                int n=r.MapCount();
                                for (int i=0;i<n;i++) log.Names[r.Integer()]=r.String();
                                break;
                            default: r.Skip(); break;
                        }
                    });
                    break;
                case "Records": Array(Record); break;
                default: r.Skip(); break;
            }
        });
        if (!r.AtEnd) throw new InvalidDataException(L.T("badGame"));
        return log;
    }
}
