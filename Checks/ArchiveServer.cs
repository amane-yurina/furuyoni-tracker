using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed class ArchiveServer : HttpMessageHandler
{
    public int Requests;
    public byte[] Archive { get; set; }
    public ArchiveServer(IEnumerable<string> ids)
    {
        var image = BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{255,64,64,255},4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var png = new MemoryStream();
        encoder.Save(png);
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer,ZipArchiveMode.Create,true))
        {
            foreach (string goddess in new[]{"01","05"})
            {
                using var portrait = zip.CreateEntry($"furuyoni_commons_re/old_series/furuyoni_na/tarots/tarot_{goddess}.png").Open();
                png.Position=0;
                png.CopyTo(portrait);
            }
            foreach (string id in ids.Where(id=>id!="na_01_yurina_o_n_5_s9_2").Append("na_01_yurina_o_n_5_s9_5").Append("na_06_yukihi_o_s_3").Distinct().Append("na_01_yurina_o_n_5_s9_5"))
            {
                using var entry = zip.CreateEntry("cards/" + id + ".png").Open();
                png.Position = 0;
                png.CopyTo(entry);
            }
        }
        Archive = buffer.ToArray();
    }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
    {
        if(request.RequestUri?.AbsoluteUri != Furuyoni.CommonsInstaller.ArchiveUrl) throw new InvalidOperationException("Wrong archive URL");
        Interlocked.Increment(ref Requests);
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(Archive)});
    }
}
