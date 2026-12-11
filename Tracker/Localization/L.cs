using System.Windows;
namespace Furuyoni;
internal static class L
{
    static Dictionary<string,string> strings = [];
    static ResourceDictionary? active;
    public static int Index { get; private set; }
    public static void Set(string language)
    {
        var dict=new ResourceDictionary { Source=new Uri($"/FuruyoniTracker;component/Localization/Strings.{language}.xaml",UriKind.Relative) };
        strings=dict.Keys.Cast<string>().ToDictionary(k=>k,k=>(string)dict[k]);
        var resources=Application.Current.Resources.MergedDictionaries;
        if(active!=null) resources.Remove(active);
        resources.Add(dict);
        active=dict;
        Index=language=="en"?2:language=="ja"?1:0;
    }
    public static string T(string key,params object?[] args)
    {
        var format=strings.GetValueOrDefault(key,key);
        return args.Length==0?format:string.Format(format,args);
    }
}
