using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Furuyoni;

internal static class ReplaySharingChecks
{
    sealed class TestUploader : IReplayUploader
    {
        public Uri PrivacyPolicyUri { get; } = new("https://example.test/privacy");
        public string Destination => "test";
        public ConcurrentDictionary<string,bool> Stored { get; } = new();
        public ConcurrentQueue<int> Batches { get; } = new();
        public ReplayBackoff? Delay { get; set; }
        public int? BlockAt { get; set; }
        public ReplayBackoff? ContentDelay { get; set; }
        public ConcurrentQueue<(string Hash, byte[] Gzip)> Uploads { get; } = new();
        public ReplayUploadResult Result { get; set; } = ReplayUploadResult.Stored;

        public int Logins;
        public Task LoginAsync(CancellationToken token)
        {
            Interlocked.Increment(ref Logins);
            return Task.CompletedTask;
        }
        public void ClearSession() { }
        public Task<ReplayPreparation> PrepareAsync(ReplayMetadata[] files, CancellationToken token)
        {
            Batches.Enqueue(files.Length);
            if (Delay != null) throw Delay;
            var tickets = files.Take(BlockAt ?? files.Length).TakeWhile(f => !Stored.ContainsKey(f.Sha256))
                .Select(f => new ReplayTicket(f.Sha256, "ticket", DateTimeOffset.MaxValue)).ToArray();
            bool blocked = tickets.Length == BlockAt && tickets.Length < files.Length;
            return Task.FromResult(new ReplayPreparation(tickets, blocked ? null : files.Skip(tickets.Length).FirstOrDefault()?.Sha256,
                blocked ? 60 : null));
        }
        public Task<ReplayUploadResult> UploadAsync(ReplayTicket ticket, ReadOnlyMemory<byte> gzip, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ContentDelay != null) throw ContentDelay;
            if (Result == ReplayUploadResult.Stored) Stored.TryAdd(ticket.Sha256,true);
            Uploads.Enqueue((ticket.Sha256,gzip.ToArray()));
            return Task.FromResult(Result);
        }
    }

    sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    static async Task CheckBatches(string root, Game fixture)
    {
        var dir = Directory.CreateDirectory(Path.Combine(root,"batches")).FullName;
        var games = Enumerable.Range(0,1000).Select(i =>
        {
            var bytes = BitConverter.GetBytes(i);
            var path = Path.Combine(dir,i + ".reply");
            File.WriteAllBytes(path,bytes);
            return fixture with { Hash = Convert.ToHexString(SHA256.HashData(bytes)), Source = path,
                Time = fixture.Time.AddMinutes(-i) };
        }).ToArray();
        foreach (int count in new[] { 1, 100, 101, 1000 })
        {
            var uploader = new TestUploader();
            var sharing = new ReplaySharing(dir,uploader);
            await sharing.Schedule(games[..count]);
            await sharing.Schedule(games[..count]);
            Expect(uploader.Batches.SequenceEqual(games.Take(count).Chunk(100).Select(g=>g.Length)) &&
                uploader.Uploads.Select(u=>u.Hash).SequenceEqual(games.Take(count).Select(g=>g.Hash)),
                $"{count} files uploaded in order with one prepare per hundred");
        }
        foreach (int duplicate in new[] { 0, 54, 99, 100 })
        {
            var uploader = new TestUploader();
            uploader.Stored.TryAdd(games[duplicate].Hash,true);
            var sharing = new ReplaySharing(dir,uploader);
            await sharing.Schedule(games);
            Expect(uploader.Uploads.Count == duplicate && uploader.Batches.Count == duplicate / 100 + 1,
                $"first stored duplicate at index {duplicate} ends sync");
        }
        var clock = new TestClock();
        var limited = new TestUploader { Delay = new ReplayBackoff(clock.Now.AddHours(1)) };
        var first = new ReplaySharing(dir,limited,clock);
        await first.Schedule(games[..1]);
        limited.Delay = null;
        first.Pause();
        await first.Schedule(games[..1]);
        var reopened = new ReplaySharing(dir,limited,clock);
        await reopened.Schedule(games[..1]);
        Expect(limited.Batches.Count == 1 && limited.Uploads.IsEmpty,"retry deadline survives consent toggle and restart");
        clock.Now = clock.Now.AddHours(1);
        await reopened.Schedule(games[..1]);
        Expect(limited.Uploads.Count == 1,"upload resumes when the deadline expires");
        var partial = new TestUploader { BlockAt = 1 };
        var paused = new ReplaySharing(dir,partial,clock);
        await paused.Schedule(games[..3]);
        Expect(partial.Uploads.Count == 1, "only the available prefix is sent before a reservation delay");
        partial.BlockAt = null;
        clock.Now = clock.Now.AddMinutes(1);
        partial.ContentDelay = new ReplayBackoff(clock.Now.AddSeconds(30));
        await paused.Schedule(games[..3]);
        partial.ContentDelay = null;
        await paused.Schedule(games[..3]);
        Expect(partial.Uploads.Count == 1 && partial.Batches.SequenceEqual([3,2]), "content backoff keeps the pending tickets");
        clock.Now = clock.Now.AddSeconds(30);
        await paused.Schedule(games[..3]);
        Expect(partial.Batches.Count == 2 && partial.Uploads.Select(u=>u.Hash).SequenceEqual(games.Take(3).Select(g=>g.Hash)),
            "retry resumes at the blocked file and finishes the prefix in order");
    }

    public static int Run(string sample, string root)
    {
        ReplayProtocolChecks.Run().GetAwaiter().GetResult();
        if (Directory.Exists(root)) throw new IOException("Use a fresh test directory");
        var fixtures = new ReplayLibrary(root);
        fixtures.SetFolder(sample);
        var games = fixtures.Scan().Games.Take(2).Reverse().ToArray();
        Expect(games.Length == 2, "two draft fixtures");
        CheckBatches(root, games[0]).GetAwaiter().GetResult();

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary {
            Source = new Uri("/FuruyoniTracker;component/Themes/Palette.xaml", UriKind.Relative)
        });
        using var client = new HttpClient(new ArchiveServer([]));
        var uploader = new TestUploader();
        var data = Path.Combine(root,"profile");
        var folder = Directory.CreateDirectory(Path.Combine(root,"replays")).FullName;
        Environment.SetEnvironmentVariable("FURUYONI_TRACKER_DATA",data);
        new ReplayLibrary(data).SetFolder(folder);
        File.Copy(games[0].Source,Path.Combine(folder,"first.reply"));

        app.Dispatcher.BeginInvoke(async () =>
        {
            var exit = 0;
            try
            {
                MainWindow Show(IReplayUploader? transport)
                {
                    var window = new MainWindow(client,replayUploader:transport) { ShowInTaskbar = false };
                    window.Show();
                    return window;
                }
                ReplaySharingWindow? Dialog() => app.Windows.OfType<ReplaySharingWindow>().SingleOrDefault();
                bool HasHistory(MainWindow window) => ((ListBox)window.FindName("History")).HasItems;

                var offline = Show(null);
                await Until(() => HasHistory(offline));
                Expect(Dialog() == null && AppSettings.Load(data).ShareReplays == null,"offline startup does not ask for consent");
                offline.Close();

                // Preserve a preference file written by an older version of the app.
                File.WriteAllText(Path.Combine(data,"settings.json"),"""{"Language":"ko","Zoom":100,"Images":""}""");
                var declined = Show(uploader);
                await Until(() => Dialog() != null);
                Expect(uploader.Logins == 0 && uploader.Uploads.IsEmpty,"no login or upload while first-run consent is open");
                Dialog()!.Close();
                await Until(() => AppSettings.Load(data).ShareReplays == false);
                Expect(HasHistory(declined) && uploader.Uploads.IsEmpty,"closing consent keeps local history and skips sharing");
                declined.Close();

                var repeat = Show(uploader);
                await Until(() => HasHistory(repeat));
                Expect(Dialog() == null && uploader.Uploads.IsEmpty,"declining persists across launch");
                repeat.Close();

                // A separate first-run decision begins after clearing only that preference.
                (AppSettings.Load(data) with { ShareReplays = null }).Save(data);
                var accepted = Show(uploader);
                await Until(() => Dialog() != null);
                ((Button)Dialog()!.FindName("ShareButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Until(() => uploader.Uploads.Count == 1);
                Expect(AppSettings.Load(data).ShareReplays == true && HasHistory(accepted),"accepting saves the choice and starts existing uploads");

                File.Copy(games[1].Source,Path.Combine(folder,"second.reply"));
                await Until(() => uploader.Uploads.Count == 2);
                foreach (var (hash,gzip) in uploader.Uploads)
                {
                    using var compressed = new MemoryStream(gzip);
                    using var original = new GZipStream(compressed,CompressionMode.Decompress);
                    Expect(Convert.ToHexString(SHA256.HashData(original)) == hash,"uploaded gzip preserves the original replay hash");
                }
                accepted.Close();

                var reopened = Show(uploader);
                await Until(() => HasHistory(reopened));
                await Task.Delay(250);
                Expect(Dialog() == null && uploader.Uploads.Count == 2,"accepted replays are not resent after restart");

                void AddVariant(string field)
                {
                    var latest = games[1];
                    var bytes = File.ReadAllBytes(latest.Source);
                    var key = System.Text.Encoding.ASCII.GetBytes(field);
                    var position = bytes.AsSpan().IndexOf(key);
                    Expect(position >= 0 && bytes[position + key.Length] == 0xc2, "fixture has inactive " + field);
                    bytes[position + key.Length] = 0xc3;
                    byte[] timestamp = new byte[4];
                    var seconds = checked((uint)new DateTimeOffset(latest.Time).ToUnixTimeSeconds());
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(timestamp,seconds);
                    var timeIndex = bytes.AsSpan().IndexOf(timestamp);
                    Expect(timeIndex >= 0, "fixture contains original timestamp");
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(timeIndex),seconds+60);
                    Expect(Game.Parse(bytes,field).Time > latest.Time,"variant sorts ahead of the stored replay");
                    File.WriteAllBytes(Path.Combine(folder,field + ".reply"),bytes);
                }

                uploader.Result = ReplayUploadResult.Rejected;
                AddVariant("IsDraw");
                await Until(() => uploader.Uploads.Count == 3);
                Expect(HasHistory(reopened) && AppSettings.Load(data).ShareReplays == true,
                    "a rejected upload leaves local history and the sharing preference available");

                var openOptions = FindButton(reopened,L.T("options"));
                Exception? optionsFailure = null;
                _ = app.Dispatcher.BeginInvoke(() =>
                {
                    var options = app.Windows.OfType<OptionsWindow>().Single();
                    try
                    {
                        ((Button)options.FindName("ReplaySharingButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    }
                    catch (Exception e) { optionsFailure = e; }
                    finally { options.Close(); }
                });
                openOptions.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                if (optionsFailure != null) throw optionsFailure;
                Expect(AppSettings.Load(data).ShareReplays == false,"automatic sharing can be turned off in options");
                AddVariant("IsInterrupted");
                FindButton(reopened,L.T("refresh")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Task.Delay(TimeSpan.FromSeconds(5.5));
                Expect(uploader.Uploads.Count == 3 && HasHistory(reopened),"new matches remain local after turning sharing off");
                reopened.Close();
            }
            catch (Exception e) { Console.Error.WriteLine(e); exit = 1; }
            finally { app.Shutdown(exit); }
        });
        return app.Run();
    }

    static async Task Until(Func<bool> predicate)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!predicate())
        {
            if (DateTime.UtcNow >= deadline) throw new TimeoutException("Replay sharing did not reach the expected state.");
            await Task.Delay(50);
        }
    }

    static Button FindButton(DependencyObject parent, string text) =>
        Descendants(parent).OfType<Button>().First(button => Equals(button.Content,text));

    static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    static void Expect(bool result,string message)
    {
        if (!result) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
    }
}
