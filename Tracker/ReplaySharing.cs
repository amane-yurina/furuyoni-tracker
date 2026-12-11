using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Furuyoni;

internal sealed record ReplayMetadata(string Sha256, int OriginalSize, int GzipSize);
internal sealed record ReplayTicket(string Sha256, string Token, DateTimeOffset ExpiresAt);
internal sealed record ReplayPreparation(ReplayTicket[] Tickets, string? DuplicateHash, int? RetrySeconds);
internal sealed class ReplayBackoff(DateTimeOffset until) : Exception
{
    public DateTimeOffset Until { get; } = until;
}

internal enum ReplayUploadResult { Stored, Rejected, Expired }

internal interface IReplayUploader
{
    Uri PrivacyPolicyUri { get; }
    string Destination { get; }
    Task LoginAsync(CancellationToken token);
    void ClearSession();
    Task<ReplayPreparation> PrepareAsync(ReplayMetadata[] files, CancellationToken token);
    Task<ReplayUploadResult> UploadAsync(ReplayTicket ticket, ReadOnlyMemory<byte> gzip, CancellationToken token);
}

internal sealed class ReplaySharing
{
    sealed record Candidate(int Index, ReplayMetadata Metadata, byte[] Gzip);
    sealed record PreparedBatch(List<Candidate> Files, ReplayPreparation Response)
    {
        public int Sent { get; set; }
    }
    sealed class Scan(Game[] games)
    {
        public Game[] Games { get; } = games;
        public int Next { get; set; }
        public PreparedBatch? Pending { get; set; }
        public bool Complete { get; set; }
    }

    readonly IReplayUploader uploader;
    readonly TimeProvider clock;
    readonly string retryPath;
    readonly HashSet<string> rejected = new(StringComparer.Ordinal);
    CancellationTokenSource? batch;
    Scan? scan;
    DateTimeOffset retryAfter;

    public ReplaySharing(string dataDir, IReplayUploader uploader, TimeProvider? clock = null)
    {
        this.uploader = uploader;
        this.clock = clock ?? TimeProvider.System;
        var destination = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uploader.Destination)));
        retryPath = Path.Combine(dataDir, $"replay-retry-{destination}.txt");
        try
        {
            if (File.Exists(retryPath))
                DateTimeOffset.TryParseExact(File.ReadAllText(retryPath), "O", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out retryAfter);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Trace.TraceWarning(e.Message); }
    }

    public Uri PrivacyPolicyUri => uploader.PrivacyPolicyUri;

    // Called by the UI timer with the library's newest-first snapshot.
    public async Task Schedule(Game[] games)
    {
        if (batch != null || games.Length == 0 || clock.GetUtcNow() < retryAfter) return;
        if (scan == null || !scan.Games.SequenceEqual(games)) scan = new Scan(games);
        var current = scan;
        if (current.Complete) return;

        using var cancellation = new CancellationTokenSource();
        batch = cancellation;
        try { await Task.Run(() => UploadBatch(current, cancellation.Token)); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (ReplayBackoff e)
        {
            retryAfter = e.Until;
            var temp = retryPath + "." + Guid.NewGuid() + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(retryPath)!);
                File.WriteAllText(temp, retryAfter.ToString("O", CultureInfo.InvariantCulture));
                File.Move(temp, retryPath, true);
            }
            catch (Exception io) when (io is IOException or UnauthorizedAccessException) { Trace.TraceWarning(io.Message); }
            finally { try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        catch (Exception e)
        {
            Trace.TraceWarning("Replay sharing paused after {0}.", e.GetType().Name);
            retryAfter = clock.GetUtcNow().AddSeconds(30);
        }
        finally { batch = null; }
    }

    public void Pause()
    {
        batch?.Cancel();
        uploader.ClearSession();
        scan = null;
    }

    async Task UploadBatch(Scan current, CancellationToken token)
    {
        await uploader.LoginAsync(token);
        while (current.Next < current.Games.Length)
        {
            token.ThrowIfCancellationRequested();
            if (current.Pending == null)
            {
                var files = new List<Candidate>();
                for (int index = current.Next; index < current.Games.Length && files.Count < 100; index++)
                {
                    token.ThrowIfCancellationRequested();
                    var game = current.Games[index];
                    if (rejected.Contains(game.Hash)) continue;
                    Candidate? file;
                    try { file = await Compress(game, index, token); }
                    catch (Exception e) when (files.Count > 0 && (e is IOException or UnauthorizedAccessException))
                    {
                        break; // Prepare the readable prefix, then retry this file.
                    }
                    if (file == null) rejected.Add(game.Hash);
                    else files.Add(file);
                }
                if (files.Count == 0) break;
                var response = await uploader.PrepareAsync(files.Select(f => f.Metadata).ToArray(), token);
                Validate(files, response);
                current.Pending = new(files, response);
            }

            var pending = current.Pending;
            foreach (var ticket in pending.Response.Tickets.Skip(pending.Sent))
            {
                var file = pending.Files[pending.Sent];
                token.ThrowIfCancellationRequested();
                var result = ticket.ExpiresAt <= clock.GetUtcNow() ? ReplayUploadResult.Expired :
                    await uploader.UploadAsync(ticket, file.Gzip, token);
                if (result == ReplayUploadResult.Expired)
                {
                    current.Pending = null;
                    throw new IOException("Replay upload ticket expired");
                }
                if (result == ReplayUploadResult.Rejected) rejected.Add(file.Metadata.Sha256);
                current.Next = file.Index + 1;
                pending.Sent++;
            }
            current.Pending = null;
            if (pending.Response.DuplicateHash != null) break;
            if (pending.Response.RetrySeconds is int seconds)
                throw new ReplayBackoff(clock.GetUtcNow().AddSeconds(seconds));
        }
        current.Complete = true;
    }

    static void Validate(List<Candidate> files, ReplayPreparation response)
    {
        var tickets = response.Tickets;
        if (tickets == null || tickets.Length > files.Count) throw new InvalidDataException();
        for (int i = 0; i < tickets.Length; i++)
            if (tickets[i] == null || string.IsNullOrWhiteSpace(tickets[i].Token) ||
                !string.Equals(files[i].Metadata.Sha256, tickets[i].Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unexpected replay ticket");
        bool duplicate = response.DuplicateHash != null;
        bool delayed = response.RetrySeconds.HasValue;
        if ((duplicate && delayed) || (tickets.Length < files.Count) != (duplicate || delayed) ||
            response.RetrySeconds is <= 0 || (duplicate && !string.Equals(response.DuplicateHash,
                files[tickets.Length].Metadata.Sha256, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Unexpected replay batch boundary");
    }

    static async Task<Candidate?> Compress(Game game, int index, CancellationToken token)
    {
        using var input = File.OpenRead(game.Source);
        if (input.Length is 0 or > 8 * 1024 * 1024) return null;
        var bytes = new byte[(int)input.Length];
        await input.ReadExactlyAsync(bytes, token);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != game.Hash)
            throw new IOException("Replay changed since the library scan");
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            await gzip.WriteAsync(bytes, token);
        if (compressed.Length > 256 * 1024) return null;
        return new(index, new(game.Hash, bytes.Length, (int)compressed.Length), compressed.ToArray());
    }
}
