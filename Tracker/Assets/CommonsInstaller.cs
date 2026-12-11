using System.IO;
using System.IO.Compression;
using System.Net.Http;

namespace Furuyoni;

internal sealed class CommonsInstaller(string dataDir, HttpClient client,string? localArchive=null)
{
    internal const string ArchiveUrl = "https://df32weruywl84.cloudfront.net/furuyoni_commons_re.zip";
    public string Folder => Path.Combine(dataDir, "commons-cards");
    public bool Ready => File.Exists(Path.Combine(Folder, ".index-v3"));

    public async Task Install(IProgress<long> progress, CancellationToken token)
    {
        if (Ready) return;
        Directory.CreateDirectory(dataDir);
        // Serialize installations from multiple windows/processes. A closed process releases this handle.
        using var claim = new FileStream(Path.Combine(dataDir, "commons-install.lock"),
            FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        if (Ready) return;

        string archive = Path.Combine(dataDir, "commons-download.tmp");
        string staging = Path.Combine(dataDir, "commons-staging");
        Directory.CreateDirectory(staging);
        // Staging is flat and contains only files created by this installer.
        void ClearStaging()
        {
            if (!Directory.Exists(staging)) return;
            foreach (string file in Directory.EnumerateFiles(staging)) File.Delete(file);
            Directory.Delete(staging);
        }
        try
        {
            ClearStaging();
            Directory.CreateDirectory(staging);
            bool useLocal = false;
            if (File.Exists(localArchive))
            {
                try
                {
                    using var existing = ZipFile.OpenRead(localArchive);
                    useLocal = existing.GetEntry("furuyoni_commons_re/old_series/furuyoni_na/tarots/tarot_01.png") != null;
                }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { }
            }
            if (!useLocal)
            using (var response = await client.GetAsync(ArchiveUrl, HttpCompletionOption.ResponseHeadersRead, token))
            {
                response.EnsureSuccessStatusCode();
                await using var input = await response.Content.ReadAsStreamAsync(token);
                await using var output = File.Create(archive);
                byte[] buffer = new byte[131072];
                long downloaded = 0, nextUpdate = 0;
                int count;
                while ((count = await input.ReadAsync(buffer, token)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, count), token);
                    downloaded += count;
                    if (downloaded >= nextUpdate)
                    {
                        progress.Report(downloaded);
                        nextUpdate = downloaded + (4L << 20);
                    }
                }
                if (response.Content.Headers.ContentLength is long length && downloaded != length)
                    throw new EndOfStreamException();
            }
            progress.Report(-1);
            using (var zip = ZipFile.OpenRead(useLocal ? localArchive! : archive))
            {
                if (GoddessPortraits.Extract(zip,staging,token)==0) throw new InvalidDataException(L.T("noCardImages"));
                var files = zip.Entries.Where(e => !e.FullName.StartsWith("__MACOSX/", StringComparison.Ordinal))
                    .Select(e => (entry:e, key:CardImageKeys.FromFile(e.Name),
                        ext:Path.GetExtension(e.Name).ToLowerInvariant()))
                    .Where(x => x.ext is ".jpg" or ".jpeg" or ".png")
                    .Where(x => x.key != null)
                    .GroupBy(x => x.key);
                int extracted = 0;
                foreach (var group in files)
                {
                    token.ThrowIfCancellationRequested();
                    var item = group.OrderByDescending(x => CommonsImageResolver.ExactFilename(x.key!,x.entry.Name))
                        .ThenByDescending(x => x.entry.Length)
                        .ThenBy(x => x.entry.FullName,StringComparer.Ordinal).First();
                    // Only catalog identifiers become filenames. Archive paths are never extracted.
                    using var source = item.entry.Open();
                    await using var target = File.Create(Path.Combine(staging, item.key + item.ext));
                    await source.CopyToAsync(target, token);
                    extracted++;
                }
                if (extracted == 0) throw new InvalidDataException(L.T("noCardImages"));
            }
            token.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Folder);
            foreach (string file in Directory.EnumerateFiles(staging))
            {
                token.ThrowIfCancellationRequested();
                File.Move(file,Path.Combine(Folder,Path.GetFileName(file)),true);
            }
            // Old caches stay usable during download. Publish the new marker after all files are in place.
            File.WriteAllText(Path.Combine(Folder, ".index-v3"), "3");
        }
        finally
        {
            File.Delete(archive);
            ClearStaging();
        }
    }
}
