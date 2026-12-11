using System.IO;
using System.Security.Cryptography;

namespace Furuyoni;
internal enum Outcome { Win, Loss, Draw, Interrupted }
internal sealed record Game(string Hash, string Source, DateTime Time, string Mine, string Opponent, bool Confirmed,
    Outcome Result, int? Rule, int? Version, bool AI, string MyCandidates, string OpponentCandidates)
{
    public bool? WentFirst { get; init; }
    public int? Cycle { get; init; }
    public long? FinalTurn { get; init; }
    public string GameSummary => $"{(WentFirst is bool first ? L.T(first ? "wentFirst" : "wentSecond") : "?")} · {L.T("cycleTurn",Cycle?.ToString() ?? "?",FinalTurn?.ToString() ?? "?")} · {ResultLabel}";
    public string DaysAgo => RelativeDate(DateTime.Today);
    internal string RelativeDate(DateTime today)
    {
        int days=Math.Max(0,(today.Date-Time.Date).Days);
        return L.T(days==1 ? "oneDayAgo" : "daysAgo",days);
    }
    static bool DraftMatches(string candidates,string played)
    {
        var trio = candidates.Split(',');
        var pair = played.Split(',');
        return trio.Length == 3 && trio.Distinct().Count() == 3 && pair.Length == 2 &&
            pair[0] != pair[1] && pair.All(trio.Contains) && trio.All(id => long.TryParse(id,out var n) && n > 0);
    }
    public bool IsDraft => Confirmed && DraftMatches(MyCandidates,Mine) && DraftMatches(OpponentCandidates,Opponent);
    public string MineName => Names.Display(Mine);
    public string OpponentName => Names.Display(Opponent);
    public string DateLabel => Time.ToString("MM.dd  HH:mm");
    public string ResultLabel => L.T(Result switch { Outcome.Win => "win", Outcome.Loss => "loss", Outcome.Draw => "draw", _ => "interrupt" });
    public string Detail => $"{Time:yyyy.MM.dd HH:mm}\n{L.T(AI ? "ai" : "noAI")}  ·  {L.T("rule")} {Rule}  ·  {L.T("version")} {Version}\n{(Confirmed ? "" : L.T("unknownCombo")+" · ")}{Source}";
    public static Game Parse(byte[] bytes, string path)
    {
        var r = new MessageReader(bytes);
        var progress=new ReplayProgress();
        long? local = null, time = null;
        int? rule = null, version = null;
        bool? win = null;
        bool draw = false, interrupted = false, ai = false;
        string mine = "", opponent = "";
        var players = new Dictionary<long,string>();
        string Ids()
        {
            if (r.Nil()) return "";
            int count = r.ArrayCount();
            var ids = new List<long>();
            for (int i = 0; i < count; i++) ids.Add(r.Integer());
            ids.Sort();
            return string.Join(",", ids);
        }
        void ReadPlayers()
        {
            if (r.Nil()) return;
            int count = r.ArrayCount();
            for (int i = 0; i < count; i++)
            {
                long? id = null;
                string combo = "";
                r.Map(k => { switch (k) { case "ID": id = r.Integer(); break; case "CharaIds": combo = Ids(); break; default: r.Skip(); break; } });
                if (id.HasValue) players.Add(id.Value, combo);
            }
        }
        r.Map(k =>
        {
            switch (k)
            {
                case "LocalPlayerId": local = r.Integer(); break;
                case "Time": time = r.Integer(); break;
                case "Records": progress.Read(r); break;
                case "Result": win = r.Bool(); break;
                case "IsDraw": draw = r.Bool(); break;
                case "IsInterrupted": interrupted = r.Bool(); break;
                case "CharaIds": mine = Ids(); break;
                case "OpponentCharaIds": opponent = Ids(); break;
                case "InitData":
                    if (!r.Nil()) r.Map(s => { if (s == "PlayersData") ReadPlayers(); else r.Skip(); });
                    break;
                case "MatchSetting":
                    if (!r.Nil()) r.Map(s =>
                    {
                        switch (s)
                        {
                            case "Rule": rule = checked((int)r.Integer()); break;
                            case "Version": version = checked((int)r.Integer()); break;
                            case "AiScript": ai = !r.Nil() && !string.IsNullOrWhiteSpace(r.String()); break;
                            default: r.Skip(); break;
                        }
                    });
                    break;
                default: r.Skip(); break;
            }
        });
        if (!r.AtEnd || !time.HasValue || (!win.HasValue && !draw && !interrupted)) throw new InvalidDataException(L.T("badGame"));
        string myCandidates = mine, opponentCandidates = opponent;
        bool confirmed = false;
        if (players.Count == 2 && local.HasValue && players.TryGetValue(local.Value, out var own))
        {
            var other = players.First(p => p.Key != local.Value).Value;
            if (own.Length > 0 && other.Length > 0) { mine = own; opponent = other; confirmed = true; }
        }
        return new(Convert.ToHexString(SHA256.HashData(bytes)), path, DateTimeOffset.FromUnixTimeSeconds(time.Value).LocalDateTime,
            mine, opponent, confirmed, interrupted ? Outcome.Interrupted : draw ? Outcome.Draw : win == true ? Outcome.Win : Outcome.Loss, rule, version, ai, myCandidates, opponentCandidates)
            { WentFirst=progress.WentFirst(local), Cycle=progress.Cycle(local), FinalTurn=progress.Turn };
    }
}

internal sealed record PlayedCombination(string Key, Game[] Games, int Wins, int Losses)
{
    public string Score => $"{Wins}-{Losses}";
    public double WinFraction => Wins+Losses==0 ? -1d : (double)Wins/(Wins+Losses);

    // The library supplies newest-first games. GroupBy preserves the order of first appearance.
    internal static PlayedCombination[] FromNewestFirst(IEnumerable<Game> games) =>
        games.GroupBy(game=>game.MyCandidates).Select(group=>new PlayedCombination(group.Key,group.ToArray(),
            group.Count(game=>game.Result==Outcome.Win),group.Count(game=>game.Result==Outcome.Loss))).ToArray();
}

internal static class Names
{
    static readonly string[] Korean = ["", "유리나", "사이네", "히미카", "토코요", "오보로", "유키히", "신라", "하가네", "치카게", "쿠루루", "탈리야", "라이라", "우츠로", "호노카", "코르누", "야츠하", "하츠미", "미즈키", "메구미", "카나에", "카무이", "렌리", "아키나", "시스이", "미소라", "이네라"];
    static readonly string[] Japanese = "|ユリナ|サイネ|ヒミカ|トコヨ|オボロ|ユキヒ|シンラ|ハガネ|チカゲ|クルル|サリヤ|ライラ|ウツロ|ホノカ|コルヌ|ヤツハ|ハツミ|ミズキ|メグミ|カナヱ|カムヰ|レンリ|アキナ|シスイ|ミソラ|イニル".Split('|');
    static readonly string[] English = "|Yurina|Saine|Himika|Tokoyo|Oboro|Yukihi|Shinra|Hagane|Chikage|Kururu|Thallya|Raira|Utsuro|Honoka|Korunu|Yatsuha|Hatsumi|Mizuki|Megumi|Kanawe|Kamuwi|Renri|Akina|Shisui|Misora|Innealra".Split('|');
    static string[] Base => L.Index switch { 1=>Japanese, 2=>English, _=>Korean };
    static string Name(string value)
    {
        if (!int.TryParse(value, out var id)) return value;
        if (id > 0 && id < Base.Length) return Base[id];
        if (id is >= 101 and < 400 && id % 100 > 0 && id % 100 < Base.Length) return $"{Base[id % 100]} A{id / 100}";
        return $"{L.T("goddess")} #{id}";
    }
    public static string Display(string key) => key.Length == 0 ? L.T("unknownCombo") : string.Join(" · ", key.Split(',').Select(Name));
}
internal sealed record Standing(string Key, int Wins, int Losses, int Games)
{
    public string ActiveOpponent { get; init; } = "";
    public static Standing[] Matchups(Game[] newestFirst,Game selected) =>
        Group(newestFirst,g => g.OpponentCandidates).Select(row => row with
        {
            ActiveOpponent = (row.Key == selected.OpponentCandidates ? selected :
                newestFirst.First(g => g.OpponentCandidates == row.Key)).Opponent
        }).ToArray();

    public int Decided => Wins + Losses;
    public double Rate => Decided == 0 ? 0 : 100.0 * Wins / Decided;
    public string Label => Names.Display(Key);
    public string Score => L.T("score",Games,Wins,Losses);
    public string Percent => Decided == 0 ? "—" : $"{Rate:0.#}%";
    public static Standing[] Group(IEnumerable<Game> games, Func<Game,string> key) => games.Where(g => g.Confirmed).GroupBy(key)
        .Select(g => new Standing(g.Key, g.Count(x => x.Result == Outcome.Win), g.Count(x => x.Result == Outcome.Loss), g.Count()))
        .OrderByDescending(s => s.Rate).ThenByDescending(s => s.Decided).ThenBy(s => s.Key, StringComparer.Ordinal).ToArray();
}
