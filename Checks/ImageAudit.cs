using System.IO;
using System.Text;
using Furuyoni;

internal static class ImageAudit
{
    public static int Run(string replays,string cache,string output)
    {
        var resolver = CommonsImageResolver.Scan(cache);
        var cards = new HashSet<string>();
        foreach (var file in Directory.EnumerateFiles(replays,"*.reply"))
        {
            var game = Game.Parse(File.ReadAllBytes(file),file);
            var decks = ReplayDeckReader.Read(game);
            foreach (var deck in new[]{decks.Mine,decks.Other})
                cards.UnionWith(deck.Normal.Concat(deck.Special).Concat(deck.Unclassified ?? []));
        }
        using var writer = new StreamWriter(output,false,new UTF8Encoding(true));
        writer.WriteLine("카드 ID,한국어 이름,현재 캐시 표시 상태,이미지 파일명,리플레이에서 사용");
        int exact=0, alternate=0, missing=0;
        foreach (string card in cards.Union(CardCatalog.Names.Keys).OrderByDescending(cards.Contains).ThenBy(id=>id,StringComparer.Ordinal))
        {
            var path=resolver.Find(card,out string key);
            if (cards.Contains(card))
            {
                if (path==null) missing++; else if(key==card) exact++; else alternate++;
            }
            string[] fields=[card,CardCatalog.Title(card),path==null?"캐시 보완 필요":key==card?"일치":"다른 판본 이미지",Path.GetFileName(path)??"",cards.Contains(card)?"예":"아니요"];
            writer.WriteLine(string.Join(",",fields.Select(s=>"\""+s.Replace("\"","\"\"")+"\"")));
        }
        Console.WriteLine($"{cards.Count} cards: {exact} exact, {alternate} other edition, {missing} missing");
        return 0;
    }
}
