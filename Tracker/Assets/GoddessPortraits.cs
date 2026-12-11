using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Furuyoni;

internal static class GoddessPortraits
{
    // Face centres measured on 78 by 96 previews of the Commons tarot sheets.
    static readonly Dictionary<string,(int X,int Y)> Faces = new()
    {
        ["01"]=(36,16), ["01_a1"]=(39,15), ["01_a2"]=(39,14),
        ["02"]=(38,14), ["02_a1"]=(37,13), ["02_a2"]=(35,14),
        ["03"]=(40,16), ["03_a1"]=(40,14), ["04"]=(38,24), ["04_a1"]=(37,21), ["04_a2"]=(38,24),
        ["05"]=(42,18), ["05_a1"]=(40,17), ["05_a2"]=(44,16),
        ["06"]=(39,14), ["06_a1"]=(31,16), ["07"]=(38,20), ["07_a1"]=(35,18),
        ["08"]=(34,22), ["08_a1"]=(37,18), ["09"]=(38,14), ["09_a1"]=(36,24),
        ["10"]=(37,15), ["10_a1"]=(37,16), ["10_a2"]=(43,18),
        ["11"]=(40,12), ["11_a1"]=(38,14), ["12"]=(42,20), ["12_a1"]=(39,19),
        ["13"]=(39,21), ["13_a1"]=(39,16), ["14"]=(38,19), ["14_a1"]=(38,20),
        ["15"]=(37,12), ["15_a1"]=(38,14), ["16"]=(38,17), ["16_a1"]=(36,14), ["16_aa1"]=(39,15),
        ["17"]=(36,17), ["17_a1"]=(37,15), ["18"]=(40,24), ["19"]=(39,16), ["19_a1"]=(38,15),
        ["20"]=(36,20), ["21"]=(38,25), ["22"]=(38,23), ["22_a1"]=(38,22),
        ["23"]=(35,24), ["24"]=(39,18), ["25"]=(38,19),
        ["26_o1"]=(39,17), ["26_o2"]=(37,16), ["26_o3"]=(36,25)
    };

    public static IEnumerable<string> Keys(string card)
    {
        if (!CardCatalog.HasKey(card)) yield break;
        var parts = card.Split('_');
        if (parts.Length < 5 || parts[3] == "tokoyo") yield break; // Saine/Tokoyo's shared card.
        if (parts[1] == "26" && parts[3] == "o") yield return "26_o1";
        string variant = parts[1] + "_" + parts[3];
        if (Faces.ContainsKey(variant)) yield return variant;
        if (Faces.ContainsKey(parts[1])) yield return parts[1];
    }

    public static int Extract(ZipArchive zip,string folder,CancellationToken token)
    {
        var count = 0;
        foreach (var (key,face) in Faces)
        {
            token.ThrowIfCancellationRequested();
            string file = key switch
            {
                "15_a1" => "furuyoni_re/tarots/tarot_15_korunu_a1.png",
                "19_a1" => "furuyoni_re/tarots/tarot_19_megumi_a1.png",
                _ => "old_series/furuyoni_na/tarots/tarot_" + key + ".png"
            };
            var entry = zip.GetEntry("furuyoni_commons_re/" + file);
            if (entry == null) continue;
            using var stream = entry.Open();
            using var data = new MemoryStream();
            stream.CopyTo(data);
            data.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.DecodePixelWidth = 384;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = data;
            bitmap.EndInit();
            int w = bitmap.PixelWidth, h = bitmap.PixelHeight;
            int side = Math.Min(h,Math.Max(1,w * 28 / 78));
            int x = Math.Clamp(w * face.X / 78 - side/2,0,w-side);
            int y = Math.Clamp(h * face.Y / 96 - side/2,0,h-side);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(new CroppedBitmap(bitmap,new Int32Rect(x,y,side,side))));
            using var output = File.Create(Path.Combine(folder,"portrait_" + key + ".png"));
            encoder.Save(output);
            count++;
        }
        return count;
    }
}
