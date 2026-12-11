using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;

namespace Furuyoni;

internal sealed class SupabaseReplayUploader(HttpClient client, Uri endpoint, string publishableKey, Uri privacy,
    Func<CngKey>? openKey = null) : IReplayUploader
{
    sealed record Challenge(Guid Id, string Message);
    sealed record Login(Guid Account, string Token);
    readonly object gate = new();
    Login? session;
    DateTimeOffset renewAt;
    public Uri PrivacyPolicyUri => privacy;
    public string Destination => endpoint.AbsoluteUri;

    internal SupabaseReplayUploader(HttpClient client) : this(client,
        new Uri("https://oetkwidflirrastvqups.supabase.co/functions/v1/replays/"),
        "sb_publishable_TuICqpthWFZbt3EcPL2JXA_fVrgGaug",
        new Uri("https://github.com/amane-yurina/furuyoni-tracker")) { }

    CngKey OpenKey()
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(endpoint.AbsoluteUri));
        var name = "FuruyoniReplay-" + Convert.ToHexString(digest);
        if (CngKey.Exists(name)) return CngKey.Open(name);
        try
        {
            return CngKey.Create(CngAlgorithm.ECDsaP256, name, new CngKeyCreationParameters {
                KeyUsage = CngKeyUsages.Signing, ExportPolicy = CngExportPolicies.None
            });
        }
        catch (CryptographicException) when (CngKey.Exists(name)) { return CngKey.Open(name); }
    }

    async Task<HttpResponseMessage> Post(string route, HttpContent content, string? bearer, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, route)) { Content = content };
        request.Headers.Add("apikey", publishableKey);
        if (bearer != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        var response = await client.SendAsync(request, token);
        if (response.StatusCode == HttpStatusCode.TooManyRequests ||
            (response.StatusCode == HttpStatusCode.Conflict && response.Headers.Contains("Retry-After")))
        {
            using (response)
            {
                var now = DateTimeOffset.UtcNow;
                var retry = response.Headers.RetryAfter;
                throw new ReplayBackoff(retry?.Date ?? now.Add(retry?.Delta ?? TimeSpan.FromSeconds(30)));
            }
        }
        return response;
    }

    public async Task LoginAsync(CancellationToken token)
    {
        lock (gate) { if (session != null && renewAt > DateTimeOffset.UtcNow) return; }
        token.ThrowIfCancellationRequested();
        using var key = openKey?.Invoke() ?? OpenKey();
        using var signer = new ECDsaCng(key);
        var spki = Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo());
        using var start = await Post("auth/challenge", JsonContent.Create(new { spki }), null, token);
        start.EnsureSuccessStatusCode();
        var challenge = await start.Content.ReadFromJsonAsync<Challenge>(token) ?? throw new HttpRequestException("Missing challenge");
        var message = Convert.FromBase64String(challenge.Message);
        var prefix = Encoding.UTF8.GetBytes($"furuyoni-replays-v1\n{challenge.Id:D}\n");
        if (message.Length != prefix.Length + 32 || !message.AsSpan().StartsWith(prefix))
            throw new CryptographicException("Invalid replay challenge");
        var signature = Convert.ToBase64String(signer.SignData(message, HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        using var finish = await Post("auth/verify", JsonContent.Create(new { challenge.Id, signature }), null, token);
        finish.EnsureSuccessStatusCode();
        var login = await finish.Content.ReadFromJsonAsync<Login>(token) ?? throw new HttpRequestException("Missing session");
        lock (gate)
        {
            token.ThrowIfCancellationRequested();
            session = login;
            renewAt = DateTimeOffset.UtcNow.AddMinutes(29);
        }
    }

    public void ClearSession() { lock (gate) session = null; }

    public async Task<ReplayPreparation> PrepareAsync(ReplayMetadata[] files, CancellationToken token)
    {
        await LoginAsync(token);
        string? bearer;
        lock (gate) bearer = session?.Token;
        token.ThrowIfCancellationRequested();
        using var prepared = await Post("uploads/prepare", JsonContent.Create(new { files }), bearer, token);
        if (prepared.StatusCode == HttpStatusCode.Unauthorized) ClearSession();
        prepared.EnsureSuccessStatusCode();
        return await prepared.Content.ReadFromJsonAsync<ReplayPreparation>(token) ?? throw new HttpRequestException("Missing preparation");
    }

    public async Task<ReplayUploadResult> UploadAsync(ReplayTicket ticket, ReadOnlyMemory<byte> gzip, CancellationToken token)
    {
        using var result = await Post("uploads/content", new ReadOnlyMemoryContent(gzip), ticket.Token, token);
        if (result.StatusCode == HttpStatusCode.Unauthorized) return ReplayUploadResult.Expired;
        if ((int)result.StatusCode is 413 or 422) return ReplayUploadResult.Rejected;
        result.EnsureSuccessStatusCode();
        return ReplayUploadResult.Stored;
    }
}
