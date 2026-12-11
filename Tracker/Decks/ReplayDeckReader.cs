using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
namespace Furuyoni;

internal enum MainCardType { Attack=1, Enchantment=2, Action=3 }
internal enum SubCardType { None=0, Response=1, FullPower=2 }
internal readonly record struct CardType(MainCardType Main, SubCardType Sub);
internal sealed record Deck(string[] Normal, string[] Special, string Status, string[]? Unclassified = null)
{
    internal Dictionary<string,CardType?> RecordedTypes { get; } = new();
    internal Dictionary<string,long> InitialCosts { get; } = new();
    internal CardType? TypeOf(string key) => RecordedTypes.TryGetValue(key,out var type) ? type : CardCatalog.PrintedType(key);
}
internal sealed record MatchDecks(Deck Mine, Deck Other);
internal static class CardCatalog
{
    static Dictionary<string,T> Load<T>(string file)
    {
        using var stream = typeof(CardCatalog).Assembly.GetManifestResourceStream("FuruyoniTracker.Decks." + file)!;
        return JsonSerializer.Deserialize<Dictionary<string,T>>(stream)!;
    }
    static readonly Dictionary<string,string[]> Titles = Load<string[]>("card-names.json");
    internal static readonly Dictionary<string,string> Numeric = Load<string>("card-ids.json");
    // Exact printing IDs with consistent initial types; keys with conflicting observations are omitted.
    static readonly Dictionary<string,int[]> Types = Load<int[]>("card-types.json");
    internal static CardType? PrintedType(string key) => Types.TryGetValue(key,out var pair)
        ? new CardType((MainCardType)pair[0],(SubCardType)pair[1]) : null;
    internal static IReadOnlyDictionary<string,string[]> Names => Titles;
    public static bool HasKey(string key) => Titles.ContainsKey(key);
    public static string Title(string key) => Titles.TryGetValue(key, out var names) && names[L.Index].Length > 0 ? names[L.Index] : key;
}
internal static class ReplayDeckReader
{
    sealed record Zone(long Id,long Owner,long Type,long[] Cards);
    sealed record Card(long Id,long Owner,long Zone,long? Main,long? Sub,long? Cost);
    public static MatchDecks Read(Game game)
    {
        byte[] data = File.ReadAllBytes(game.Source);
        if (Convert.ToHexString(SHA256.HashData(data)) != game.Hash) throw new IOException(L.T("changed"));
        var r = new MessageReader(data);
        long local = 0;
        long[] selected = [], bot = [];
        bool firstState = true;
        var zones = new List<Zone>();
        var cards = new List<Card>();
        var names = new Dictionary<long,string>();
        void Array(Action read)
        {
            if (r.Nil()) return;
            int n = r.ArrayCount();
            for (int i=0;i<n;i++) read();
        }
        long[] Ids() { var list = new List<long>(); Array(() => list.Add(r.Integer())); return list.ToArray(); }
        void ReadZone()
        {
            long id=0, owner=0, type=0;
            long[] ids=[];
            r.Map(k=> { switch(k) {
                case "ID": id=r.Integer(); break; case "PlayerId": owner=r.Integer(); break;
                case "Type": type=r.Integer(); break; case "Cards": ids=Ids(); break; default: r.Skip(); break;
            }});
            zones.Add(new(id,owner,type,ids));
        }
        void ReadCard()
        {
            long id=0, owner=0, zone=0;
            long? main=null, sub=null, cost=null;
            r.Map(k=> { switch(k) { case "ID": id=r.Integer(); break; case "OwnerId": owner=r.Integer(); break;
                case "Zone": zone=r.Integer(); break;
                case "MainType": if (!r.Nil()) main=r.Integer(); break;
                case "SubType": if (!r.Nil()) sub=r.Integer(); break;
                case "Cost": if (!r.Nil()) cost=r.Integer(); break;
                default: r.Skip(); break; }});
            cards.Add(new(id,owner,zone,main,sub,cost));
        }
        r.Map(k=> { switch(k) {
            case "LocalPlayerId": local=r.Integer(); break;
            case "InitData":
                if (!r.Nil()) r.Map(s=> { switch(s) {
                    case "SelectedCards": selected=Ids(); break;
                    case "CardZones": Array(ReadZone); break;
                    case "AllCardsData": int n=r.MapCount(); for(int i=0;i<n;i++) names[r.Integer()]=r.String(); break;
                    default: r.Skip(); break;
                }}); break;
            case "MatchSetting":
                if (!r.Nil()) r.Map(s=> { if(s=="BotCardList") bot=Ids(); else r.Skip(); }); break;
            case "Records":
                Array(()=> {
                    if (!firstState) { r.Skip(); return; }
                    r.Map(s=> {
                        if(s!="GameState") { r.Skip(); return; }
                        if(r.Nil()) return;
                        r.Map(t=> { if(t=="CardsStatus") { Array(ReadCard); firstState=cards.Count==0; } else r.Skip(); });
                    });
                }); break;
            default: r.Skip(); break;
        }});
        Deck Resolve(long owner,bool own)
        {
            bool complete=true;
            string[] Group(long type)
            {
                var zone=zones.FirstOrDefault(z=>z.Owner==owner && z.Type==type);
                if(zone==null) { complete=false; return []; }
                var ids=own && type==257 ? selected : zone.Cards;
                if(ids.Length!=0 && ids.All(names.ContainsKey)) return ids.Select(id=>names[id]).ToArray();
                var resolved=cards.Where(c=>c.Owner==owner && c.Zone==zone.Id && names.ContainsKey(c.Id)).Select(c=>names[c.Id]).ToArray();
                if(resolved.Length!=zone.Cards.Length) complete=false;
                var direct=ids.Where(names.ContainsKey).Select(id=>names[id]).ToArray();
                if(direct.Length>resolved.Length) return direct;
                return resolved;
            }
            var normal=Group(257); var special=Group(261);
            if(!own && game.AI && normal.Length+special.Length==0 && bot.Length>0)
            {
                var known=bot.Select(id=>game.Version is 0 or 4117 && CardCatalog.Numeric.TryGetValue(id.ToString(),out var key) ? key : $"#{id}").ToArray();
                return new(known.Where(k=>k.Contains("_n_")).ToArray(),known.Where(k=>k.Contains("_s_") && !k.Contains("_n_")).ToArray(),"botConfig",known.Where(k=>!k.Contains("_n_") && !k.Contains("_s_")).ToArray());
            }
            return new(normal,special,normal.Length+special.Length==0?"unknown":complete?"complete":"partial");
        }
        var decks = new MatchDecks(Resolve(local,true),Resolve(local==1?2:1,false));
        foreach (var card in cards)
        {
            if (!names.TryGetValue(card.Id,out var key)) continue;
            var deck = card.Owner==local ? decks.Mine : decks.Other;
            if (card.Cost is {} cost) deck.InitialCosts[key]=cost;
            if (card.Main==null) continue;
            CardType? type = null;
            if (card.Main is >=1 and <=3)
            {
                var main = (MainCardType)card.Main.Value;
                var sub = card.Sub is >=0 and <=2 ? (SubCardType)card.Sub.Value : SubCardType.None;
                if (card.Sub==null && CardCatalog.PrintedType(key) is {} printed && printed.Main==main) sub=printed.Sub;
                type = new(main,sub);
            }
            deck.RecordedTypes[key]=type;
        }
        return decks;
    }
}
