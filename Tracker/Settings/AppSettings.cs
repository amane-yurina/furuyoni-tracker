using System.IO;
using System.Text.Json;
namespace Furuyoni;
internal sealed record AppSettings(string Language="system",int Zoom=100,string Images="",bool? ShareReplays=null)
{
    internal string DisplayLanguage => ResolveLanguage(Language,System.Globalization.CultureInfo.CurrentUICulture);
    internal static string ResolveLanguage(string preference,System.Globalization.CultureInfo system)
    {
        if (preference is "ko" or "ja" or "en") return preference;
        return system.TwoLetterISOLanguageName switch { "ko"=>"ko", "ja"=>"ja", _=>"en" };
    }
    internal static readonly int[] Steps=[75,90,100,110,125,150,175,200];
    public static AppSettings Load(string dir)
    {
        try {
            var value=JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path.Combine(dir,"settings.json"))) ?? new();
            return value with { Language=value.Language is "system" or "ko" or "ja" or "en"?value.Language:"system", Zoom=Steps.Contains(value.Zoom)?value.Zoom:100, Images=value.Images??"" };
        } catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }
    public void Save(string dir)
    {
        Directory.CreateDirectory(dir);
        string temp=Path.Combine(dir,Guid.NewGuid()+".tmp");
        try { File.WriteAllText(temp,JsonSerializer.Serialize(this)); File.Move(temp,Path.Combine(dir,"settings.json"),true); }
        finally { File.Delete(temp); }
    }
}
