using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.IO;
using System.Security.Cryptography;

namespace Furuyoni;

internal enum CardSide { Mine, Opponent }
internal enum CardMetric { Aura, Life, Damage, Uses, Covers }
internal enum CardEventKind { Use, BasicActionCover, Damage }

// Side is the acting card's controller. Null CardKey retains unidentifiable observations.
internal sealed record CardEvent(long Index, long LastIndex, CardEventKind Kind, CardSide? Side,
    string? CardKey, long InstanceId, CardSide? Target = null, int Aura = 0, int Life = 0);

internal sealed record CardTotal(CardSide Side, string CardKey, int Aura, int Life, int Uses, int Covers)
{
    public int Value(CardMetric metric) => metric switch
    {
        CardMetric.Aura => Aura, CardMetric.Life => Life, CardMetric.Damage => Aura + Life,
        CardMetric.Uses => Uses, CardMetric.Covers => Covers, _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };
}

internal sealed class CardStatistics
{
    public ImmutableArray<CardTotal> Cards { get; }
    internal CardStatistics(IEnumerable<CardEvent> events)
    {
        Cards = events.Where(e => e.Side.HasValue && e.CardKey != null)
            .GroupBy(e => (Side:e.Side!.Value, Key:e.CardKey!))
            .Select(g => new CardTotal(g.Key.Side,g.Key.Key,g.Sum(e=>e.Aura),g.Sum(e=>e.Life),
                g.Count(e=>e.Kind==CardEventKind.Use),g.Count(e=>e.Kind==CardEventKind.BasicActionCover)))
            .ToImmutableArray();
    }

    public IEnumerable<CardTotal> Rank(CardSide side, CardMetric metric) => Cards
        .Where(c=>c.Side==side && c.Value(metric)>0)
        .OrderByDescending(c=>c.Value(metric)).ThenBy(c=>c.CardKey,StringComparer.Ordinal);

    public static CardStatistics Aggregate(IEnumerable<ReplayAnalysis> games) =>
        new(games.DistinctBy(g=>g.Hash).SelectMany(g=>g.Events));
}

internal sealed class ReplayAnalysis(string hash, ImmutableArray<CardEvent> events)
{
    public string Hash { get; } = hash;
    public ImmutableArray<CardEvent> Events { get; } = events;
    public CardStatistics Totals { get; } = new(events);
    public IEnumerable<CardEvent> Unidentified => Events.Where(e=>e.CardKey==null || e.Side==null);
}

internal sealed class ReplayAnalyzer
{
    public static ReplayAnalyzer Shared { get; } = new();
    readonly ConcurrentDictionary<string,Lazy<ReplayAnalysis>> cache = new(StringComparer.Ordinal);

    public ReplayAnalysis Analyze(Game game)
    {
        var item = cache.GetOrAdd(game.Hash,_ => new Lazy<ReplayAnalysis>(() =>
        {
            var bytes = File.ReadAllBytes(game.Source);
            if (Convert.ToHexString(SHA256.HashData(bytes)) != game.Hash) throw new IOException(L.T("changed"));
            return CardResolution.Analyze(game.Hash,ReplayActions.Read(bytes));
        }));
        try { return item.Value; }
        catch
        {
            cache.TryRemove(new KeyValuePair<string,Lazy<ReplayAnalysis>>(game.Hash,item));
            throw;
        }
    }
}
