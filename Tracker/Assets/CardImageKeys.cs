using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Furuyoni;

internal static class CardImageKeys
{
    // Keep form, card kind, card number and extra/face suffixes. Only edition and season may vary.
    static string Slot(string id) => Regex.Replace(id[3..], @"_s\d+(?:_\d+)?$", "");
    static readonly ILookup<(string Slot,string Title),string> Editions = CardCatalog.Names
        .Where(pair => pair.Value[1].Length > 0)
        .ToLookup(pair => (Slot(pair.Key),pair.Value[1]), pair => pair.Key);
    static readonly Regex NumberedSlot = new(@"^(?<group>\d+_[a-z0-9]+_[a-z0-9]+_[ns])_\d+$");
    static string? NumberedGroup(string id)
    {
        var match = NumberedSlot.Match(Slot(id));
        return match.Success ? match.Groups["group"].Value : null;
    }
    static readonly ILookup<(string? Group,string Title),string> NumberedCards = CardCatalog.Names
        .ToLookup(pair => (NumberedGroup(pair.Key),pair.Value[1]), pair => pair.Key);
    static readonly Dictionary<string,string> UniqueNames = CardCatalog.Names
        .SelectMany(pair => pair.Value.Where(name => name.Length > 0).Distinct().Select(name => (name,pair.Key)))
        .GroupBy(x => x.name, StringComparer.OrdinalIgnoreCase)
        .Where(group => group.Count() == 1)
        .ToDictionary(group => group.Key, group => group.Single().Key, StringComparer.OrdinalIgnoreCase);

    public static string? FromFile(string file)
    {
        var stem = Path.GetFileNameWithoutExtension(file).Normalize(NormalizationForm.FormKC);
        string key = stem.Replace('-', '_').Replace('.', '_').ToLowerInvariant();
        // The S9.5 artwork and the digital S9-2 identifier both denote 身捌き.
        if (key == "na_01_yurina_o_n_5_s9_5") return "na_01_yurina_o_n_5_s9_2";
        if (CardCatalog.HasKey(key)) return key;
        return UniqueNames.GetValueOrDefault(stem);
    }

    public static IEnumerable<string> OtherEditions(string id)
    {
        if (!CardCatalog.Names.TryGetValue(id,out var names) || names[1].Length == 0) return [];
        var group = NumberedGroup(id);
        var moved = group == null ? Enumerable.Empty<string>() : NumberedCards[(group,names[1])]
            .Where(key => key[..3] != id[..3]);
        return Editions[(Slot(id),names[1])].Concat(moved).Distinct().Where(key => key != id && CardCatalog.Names[key][0] == names[0])
            .OrderByDescending(key => Slot(key) == Slot(id))
            .ThenByDescending(key => key.StartsWith(id[..3],StringComparison.Ordinal))
            .ThenBy(key => key.Length).ThenBy(key => key,StringComparer.Ordinal);
    }
}
