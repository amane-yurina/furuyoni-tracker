using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Furuyoni;

internal sealed class ReplayProtocolChecks : HttpMessageHandler
{
    readonly Guid id = Guid.NewGuid();
    readonly Guid account = Guid.NewGuid();
    readonly byte[] nonce = RandomNumberGenerator.GetBytes(32);
    byte[]? spki;
    int challenges;
    bool stored;
    HttpResponseMessage? throttle;
    byte[] Message => [.. Encoding.UTF8.GetBytes($"furuyoni-replays-v1\n{id:D}\n"), .. nonce];

    internal static async Task Run()
    {
        var handler = new ReplayProtocolChecks();
        using var http = new HttpClient(handler);
        using var key = CngKey.Create(CngAlgorithm.ECDsaP256);
        var uploader = new SupabaseReplayUploader(http,new Uri("https://example.test/functions/v1/replays/"),
            "sb_publishable_test",new Uri("https://example.test/privacy"),()=>CngKey.Open(key.Handle, CngKeyHandleOpenOptions.EphemeralKey));
        await uploader.LoginAsync(default);
        ReplayMetadata[] files = [new(new string('A',64),3,3)];
        var prepared = await uploader.PrepareAsync(files, default);
        var result = await uploader.UploadAsync(prepared.Tickets.Single(), new byte[]{1,2,3}, default);
        var duplicate = await uploader.PrepareAsync(files, default);
        if (result != ReplayUploadResult.Stored || duplicate.DuplicateHash != files[0].Sha256 ||
            duplicate.Tickets.Length != 0 || handler.challenges != 1)
            throw new InvalidOperationException("Session reuse or idempotent upload failed");
        uploader.ClearSession();
        await uploader.LoginAsync(default);
        if (handler.challenges != 2) throw new InvalidOperationException("Session reset failed");
        var deadline = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()+90);
        foreach (var header in new[] { "60", deadline.ToString("R"), "invalid", null })
        {
            handler.throttle = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            if (header != null) handler.throttle.Headers.TryAddWithoutValidation("Retry-After",header);
            var start = DateTimeOffset.UtcNow;
            try { await uploader.PrepareAsync(files,default); throw new InvalidOperationException("Expected backoff"); }
            catch (ReplayBackoff e)
            {
                var expected = header == deadline.ToString("R") ? deadline : start.AddSeconds(header == "60" ? 60 : 30);
                if (Math.Abs((e.Until - expected).TotalSeconds)>1) throw new InvalidOperationException("Incorrect retry deadline");
            }
        }
        Console.WriteLine("PASS CNG signature, session reuse, ticket upload and already-stored HTTP flow");
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
    {
        var route=request.RequestUri!.AbsolutePath;
        var bearer=request.Headers.Authorization?.Parameter;
        if (request.Headers.GetValues("apikey").Single() != "sb_publishable_test") throw new InvalidOperationException();
        if (throttle != null) return throttle;
        if (route.EndsWith("/content"))
        {
            if (bearer != "ticket" || !(await request.Content!.ReadAsByteArrayAsync(token)).SequenceEqual(new byte[]{1,2,3}))
                throw new InvalidOperationException("Incorrect upload body or token");
            stored=true;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
        var body=await request.Content!.ReadFromJsonAsync<JsonElement>(token);
        object response;
        if (route.EndsWith("/challenge"))
        {
            challenges++;
            spki=body.GetProperty("spki").GetBytesFromBase64();
            response=new {id,message=Convert.ToBase64String(Message)};
        }
        else if (route.EndsWith("/verify"))
        {
            using var verifier=ECDsa.Create();
            verifier.ImportSubjectPublicKeyInfo(spki!,out _);
            if (body.GetProperty("id").GetGuid()!=id || !verifier.VerifyData(Message,
                body.GetProperty("signature").GetBytesFromBase64(),HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) throw new InvalidOperationException("Invalid signature");
            response=new {account,token="session"};
        }
        else if (route.EndsWith("/prepare") && bearer=="session" && body.GetProperty("files")[0].GetProperty("gzipSize").GetInt32()==3)
        {
            var hash = body.GetProperty("files")[0].GetProperty("sha256").GetString()!;
            response=new {tickets=stored ? Array.Empty<ReplayTicket>() : [new ReplayTicket(hash,"ticket",DateTimeOffset.UtcNow.AddMinutes(5))],
                duplicateHash=stored ? hash : null};
        }
        else throw new InvalidOperationException("Unexpected HTTP request");
        return new HttpResponseMessage(HttpStatusCode.OK){Content=JsonContent.Create(response)};
    }
}
