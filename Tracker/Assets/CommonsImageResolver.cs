using System.IO;
namespace Furuyoni;
internal sealed class CommonsImageResolver
{
    readonly Dictionary<string,string> images=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string> portraits=new(StringComparer.OrdinalIgnoreCase);
    public string? BasePortrait(int id) => portraits.GetValueOrDefault(id == 26 ? "portrait_26_o1" : $"portrait_{id:00}");
    public string? GoddessPortrait(int id)
    {
        int number = id % 100;
        if (id >= 100 && portraits.TryGetValue($"portrait_{number:00}_a{id/100}",out var variant)) return variant;
        return BasePortrait(number);
    }
    public string? Portrait(string card) => GoddessPortraits.Keys(card)
        .Select(key => portraits.GetValueOrDefault("portrait_" + key)).FirstOrDefault(file => file != null);

    public static CommonsImageResolver Scan(string dir,string? cachedPortraits=null)
    {
        var index=new CommonsImageResolver();
        if (cachedPortraits != null && Directory.Exists(cachedPortraits))
            foreach (string file in Directory.EnumerateFiles(cachedPortraits,"portrait_*.png"))
                index.portraits[Path.GetFileNameWithoutExtension(file)] = file;
        if (!Directory.Exists(dir)) return index;
        var options=new EnumerationOptions { RecurseSubdirectories=true,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint };
        foreach(string file in Directory.EnumerateFiles(dir,"*",options))
        {
            if(Path.GetExtension(file).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg")) continue;
            string stem = Path.GetFileNameWithoutExtension(file);
            if (stem.StartsWith("portrait_",StringComparison.OrdinalIgnoreCase))
            {
                index.portraits[stem] = file;
                continue;
            }
            string? key = CardImageKeys.FromFile(file);
            if (key == null) continue;
            if (!index.images.TryGetValue(key,out var other) || Prefer(key,file,other))
                index.images[key] = file;
        }
        return index;
    }
    // Prefer an exact filename, then the largest copy of a known card image.
    internal static bool ExactFilename(string key,string path) =>
        string.Equals(Path.GetFileNameWithoutExtension(path),key,StringComparison.OrdinalIgnoreCase);
    static bool Prefer(string key,string candidate,string current)
    {
        bool exact = ExactFilename(key,candidate);
        if (exact != ExactFilename(key,current)) return exact;
        long candidateSize = new FileInfo(candidate).Length, currentSize = new FileInfo(current).Length;
        return candidateSize != currentSize ? candidateSize > currentSize : string.CompareOrdinal(candidate,current)<0;
    }
    public string? Find(string key) => Find(key,out _);
    public string? Find(string key,out string imageKey)
    {
        imageKey=key;
        if (images.TryGetValue(key,out var file)) return file;
        foreach (var other in CardImageKeys.OtherEditions(key))
        {
            if (!images.TryGetValue(other,out file)) continue;
            imageKey=other;
            return file;
        }
        return null;
    }
}
