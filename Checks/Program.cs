using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Furuyoni;

internal static class Program
{
    static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);i++)
        {
            var child=System.Windows.Media.VisualTreeHelper.GetChild(parent,i);
            yield return child;
            foreach(var descendant in Descendants(child)) yield return descendant;
        }
    }
    static void Expect(bool value, string description)
    {
        if (!value) throw new Exception(description);
        Console.WriteLine("PASS " + description);
    }
    static async Task Until(Func<bool> condition)
    {
        var limit = DateTime.UtcNow.AddSeconds(25);
        while (!condition() && DateTime.UtcNow < limit) await Task.Delay(100);
        if (!condition()) throw new TimeoutException("Window did not update");
    }
    static byte[] WithFlag(byte[] original, string field)
    {
        var copy = (byte[])original.Clone();
        int index = copy.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(field));
        if (index < 0 || copy[index + field.Length] != 0xc2) throw new InvalidDataException(field);
        copy[index + field.Length] = 0xc3;
        return copy;
    }
    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--portraits",var archivePath,var dest])
        {
            using var zip = System.IO.Compression.ZipFile.OpenRead(archivePath);
            Directory.CreateDirectory(dest);
            Console.WriteLine(GoddessPortraits.Extract(zip,dest,default));
            return 0;
        }
        if (args is ["--image-audit",var replays,var cache,var outputFile]) return ImageAudit.Run(replays,cache,outputFile);
        if (args is ["--replay-sharing",var sharingSamples,var sharingData]) return ReplaySharingChecks.Run(sharingSamples,sharingData);
        if (args.Length != 2) throw new ArgumentException("Pass the 64-game sample directory and a fresh writable test directory.");
        string sample = Path.GetFullPath(args[0]), data = Path.GetFullPath(args[1]);
        if (Directory.Exists(data)) throw new IOException("Use a fresh test directory");
        Environment.SetEnvironmentVariable("FURUYONI_TRACKER_DATA", data);
        var lib = new ReplayLibrary(data);
        lib.SetFolder(sample);
        var draft = lib.Scan();
        CardAnalysisChecks.Run(draft.Games);
        Expect(draft.Errors.Length==0 && draft.Games.Length==2,"two confirmed drafts in the 64-replay sample");
        Expect(draft.Games[0] is { WentFirst:false, FinalTurn:16, Cycle:4 } &&
            draft.Games[1] is { WentFirst:false, FinalTurn:18, Cycle:6 },"real drafts record local rebuilds and final board turns");
        Expect(new AppSettings().Language=="system" && AppSettings.ResolveLanguage("system",new("ja-JP"))=="ja" &&
            AppSettings.ResolveLanguage("system",new("fr-FR"))=="en" && AppSettings.ResolveLanguage("ko",new("en-US"))=="ko","system language and manual override");
        var allGames=Directory.GetFiles(sample,"*.reply").Select(path=>Game.Parse(File.ReadAllBytes(path),path)).ToArray();
        var initial = new Snapshot(allGames,[]);

        Expect(initial.Errors.Length == 0 && initial.Games.Length == 64, "64 decoded replays");
        Expect(initial.Games.Count(g => g.Result == Outcome.Win) == 34 && initial.Games.Count(g => g.Result == Outcome.Loss) == 30, "34 wins / 30 losses");
        var ranking = Standing.Group(initial.Games, g => g.Mine);
        Expect(ranking.Length == 39 && ranking.First(g => g.Key == "1,5") is { Wins:11, Losses:5 }, "39 combinations and actual starting pair");
        var decks = initial.Games.Select(ReplayDeckReader.Read).ToArray();
        var observedTypes = decks.SelectMany(d=>new[]{d.Mine,d.Other}).SelectMany(deck=>deck.RecordedTypes).ToLookup(p=>p.Key,p=>p.Value);
        Expect(observedTypes["na_01_yurina_o_n_4_s2"].Contains(new(MainCardType.Attack,SubCardType.FullPower)) &&
            observedTypes["na_05_oboro_o_n_5"].Contains(new(MainCardType.Action,SubCardType.Response)) &&
            observedTypes["re_01_yurina_o_n_6"].Contains(new(MainCardType.Enchantment,SubCardType.None)),
            "initial replay types match full-power attack, response action and enchantment");
        var missingTypes = new Deck([],[],"unknown");
        Expect(missingTypes.TypeOf("na_01_yurina_o_n_5_s9_2")==new CardType(MainCardType.Action,SubCardType.None) &&
            missingTypes.TypeOf("#unknown")==null && missingTypes.TypeOf("na_03_himika_o_n_4")==null,
            "only verified exact printings supply fallback type");
        Expect(decks.All(d=>d.Mine.Normal.Length==7 && d.Mine.Special.Length==3),"all own decks have seven normal and three special cards");
        Expect(decks.Count(d=>d.Other.Special.Length==4)==1 && decks.Count(d=>d.Other.Status=="botConfig")==3,"nonstandard opponent deck and AI configuration fallback");
        var skipped = allGames.First(g=>!g.IsDraft);
        Expect(lib.Import([skipped.Source]).Length==0 && !Directory.EnumerateFiles(Path.Combine(data,"imports"),"*.reply",SearchOption.AllDirectories).Any(),"manual import skips non-draft replays");
        var fixtures = Directory.CreateDirectory(Path.Combine(data,"draft-fixtures")).FullName;
        foreach (var g in draft.Games) File.Copy(g.Source,Path.Combine(fixtures,Path.GetFileName(g.Source)));
        // Give both real matchups the same local trio while keeping their recorded active pairs and decks.
        var variant = File.ReadAllBytes(draft.Games.Single(g=>g.MyCandidates=="1,4,5").Source);
        int trioOffset = variant.AsSpan().IndexOf("CharaIds"u8) + 8;
        Expect(variant[trioOffset]==0x93,"fixture has a three-candidate header");
        int inactiveIndex = Array.IndexOf(variant,(byte)4,trioOffset+1,3);
        variant[inactiveIndex]=2;
        File.WriteAllBytes(Path.Combine(fixtures,"variant.reply"),variant);
        lib.SetFolder(fixtures);
        initial=lib.Scan();
        var first = initial.Games[0];
        foreach (var (wins,losses,rate) in new[]{(3,1,0.75),(1,0,1.0),(0,1,0.0),(0,0,-1.0)})
        {
            var games=Enumerable.Repeat(first with { Result=Outcome.Win },wins)
                .Concat(Enumerable.Repeat(first with { Result=Outcome.Loss },losses))
                .Append(first with { Result=Outcome.Draw }).Append(first with { Result=Outcome.Interrupted });
            var combo=PlayedCombination.FromNewestFirst(games).Single();
            Expect(combo.Score==$"{wins}-{losses}" && combo.WinFraction==rate,"combination score and ring fraction "+combo.Score);
        }
        var differentPair = first with { Opponent=string.Join(",",first.OpponentCandidates.Split(',').Except(first.Opponent.Split(',')).Append(first.Opponent.Split(',')[0])) };
        var sameTrio = Standing.Matchups([first,differentPair],differentPair).Single();
        Expect(sameTrio.Games==2 && sameTrio.ActiveOpponent==differentPair.Opponent,"same opposing trio aggregates and displays selected game's active pair");
        var bytes = File.ReadAllBytes(first.Source);
        var draw = Game.Parse(WithFlag(bytes, "IsDraw"), first.Source);
        var interrupted = Game.Parse(WithFlag(bytes, "IsInterrupted"), first.Source);
        Expect(draw.Result == Outcome.Draw && interrupted.Result == Outcome.Interrupted &&
            Standing.Group([draw, interrupted], g => g.Mine)[0] is { Decided:0, Games:2, Percent:"—" }, "draw and interrupted excluded from win rate");
        var app = new Application();
        app.Resources.MergedDictionaries.Add(new ResourceDictionary {
            Source = new Uri("/FuruyoniTracker;component/Themes/Palette.xaml", UriKind.Relative)
        });
        var archive = new ArchiveServer(decks.SelectMany(d=>d.Mine.Normal));
        // Reproduce a v1 installation which filtered out the S9.5 name and all duplicate filenames.
        var legacy=Directory.CreateDirectory(Path.Combine(data,"commons-cards")).FullName;
        File.WriteAllText(Path.Combine(legacy,".complete"),"1");
        using var client = new System.Net.Http.HttpClient(archive);
        var window = new MainWindow(client) { Opacity = 0, ShowInTaskbar = false, ShowActivated = false };
        T Control<T>(string name) where T : FrameworkElement => (T)window.FindName(name);
        int exit = 0;
        window.ContentRendered += async (_, _) =>
        {
            try
            {
                var history = Control<ListBox>("History");
                var gameList=Control<ListBox>("Opponents");
                IEnumerable<string> Keys() => history.Items.Cast<PlayedCombination>().Select(row=>row.Key);
                IEnumerable<string> ExpectedKeys(IEnumerable<Game> games) => games.Select(g=>g.MyCandidates).Distinct();
                await Until(() => history.Items.Count == 2);
                Expect(history.SelectedIndex == 0 && Keys().SequenceEqual(ExpectedKeys(initial.Games)), "latest game selected in reverse chronological history");
                var filters=Control<WrapPanel>("GoddessFilters").Children.Cast<ToggleButton>().ToArray();
                void ClickGoddess(int id) => filters[id].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                bool Dimmed(int id) => filters[id].Content is System.Windows.Shapes.Ellipse { Opacity:<1 } &&
                    filters[id].Background==System.Windows.Media.Brushes.Black;
                bool Owns(Game game,int id) => game.Confirmed && game.MyCandidates.Split(',').Any(value=>int.Parse(value)%100==id);
                Expect(filters.Length==27 && filters[0].IsChecked==true,"26 goddess filters and exclusive ALL");
                ClickGoddess(1);
                Expect(Keys().SequenceEqual(ExpectedKeys(initial.Games.Where(g=>Owns(g,1)))),"own goddess including alternate forms");
                ClickGoddess(5);
                Expect(history.Items.Count>0 && Keys().SequenceEqual(ExpectedKeys(initial.Games.Where(g=>Owns(g,1)&&Owns(g,5)))),"two selections match the local pair");
                ClickGoddess(2);
                Expect(Keys().SequenceEqual(new[]{"1,2,5"}),"three selections include benched candidates");
                ClickGoddess(4);
                Expect(Enumerable.Range(1,26).All(id=>Dimmed(id)==(id!=4 && id!=5 && id!=2)), "fourth selection evicts oldest");
                ClickGoddess(4);
                ClickGoddess(5);
                ClickGoddess(2);
                Expect(filters[0].IsChecked==true && history.Items.Count==2,"deselecting the last goddess restores ALL");
                ClickGoddess(1);
                int absentPartner = Enumerable.Range(2,25).First(id => !initial.Games.Any(g=>Owns(g,1) && Owns(g,id)));
                ClickGoddess(absentPartner);
                Expect(history.Items.Count==0 && Control<ListBox>("Opponents").Items.Count==0 &&
                    Control<DeckPanel>("DeckView").Rows.Children.OfType<TextBlock>().Single().Text==L.T("noGames"),"empty filters clear all selected game data");
                ClickGoddess(0);
                Expect(!Enumerable.Range(1,26).Any(Dimmed),"ALL restores portrait brightness");
                Expect(Keys().SequenceEqual(ExpectedKeys(initial.Games)) && filters.Count(b=>b.IsChecked==true)==1,"ALL restores every replay");
                history.SelectedItem = history.Items.Cast<PlayedCombination>().First(g => g.Key == "1,2,5");
                Expect(history.Items.Count == 2 && 
                    Control<ListBox>("Opponents").Items.Cast<Game>().SequenceEqual(initial.Games.Where(g=>g.MyCandidates=="1,2,5")), "selected game's combination drives summary and matchups");
                await Until(()=>Control<DeckPanel>("DeckView").Rows.Children.OfType<Border>().Any(row=>row.Child is DockPanel strip && strip.Children.OfType<Border>().Single().Background is System.Windows.Media.ImageBrush));
                Expect(archive.Requests==1 && File.Exists(Path.Combine(data,"commons-cards",".index-v3")),"first launch downloads, extracts, applies thumbnails");
                var installed=CommonsImageResolver.Scan(legacy);
                Expect(installed.Portrait("na_01_yurina_o_n_1")!=null && installed.Portrait("na_01_yurina_a1_n_1")==installed.Portrait("na_01_yurina_o_n_1") && installed.Portrait("na_05_oboro_o_n_1")!=installed.Portrait("na_01_yurina_o_n_1"),"portrait selection and base form fallback");
                Expect(installed.Find("na_01_yurina_o_n_5_s9_2",out var bodyKey)!=null && bodyKey=="na_01_yurina_o_n_5_s9_2","body movement archive alias and duplicate entries recovered on v1 upgrade");
                Expect(installed.Find("re_06_yukihi_o_s_3",out var heartKey)!=null && heartKey=="na_06_yukihi_o_s_3","Soft Heart resolves to its named print edition");
                Expect(!CardImageKeys.OtherEditions("na_01_yurina_o_n_5_s9_2").Contains("na_01_yurina_o_n_5"),"different Yurina card in the same slot is excluded");
                Expect(CardImageKeys.OtherEditions("re_05_oboro_o_n_3").Contains("na_05_oboro_o_n_6"),"same Oboro card follows a changed number between editions");
                var opponentList=Control<ListBox>("Opponents");
                var original=(Game)gameList.SelectedItem;
                var alternate=opponentList.Items.Cast<Game>().First(g=>g.Hash!=original.Hash);
                var item=(ListBoxItem)opponentList.ItemContainerGenerator.ContainerFromItem(alternate);
                Expect(item.IsHitTestVisible && item.Focusable,"matchup rows accept pointer and keyboard selection");
                opponentList.SelectedItem=alternate;
                var chosen=(Game)gameList.SelectedItem;
                Expect(history.Items.Count==2 && chosen==alternate,
                    "choosing a game opens that exact replay");
                await Until(()=>Control<DeckPanel>("DeckView").Rows.Children.OfType<Border>().Any(row=>row.ToolTip is ToolTip));
                Expect((Game)opponentList.SelectedItem == chosen, "selected game's opponent highlighted");
                var deckView=Control<DeckPanel>("DeckView");
                var row=deckView.Rows.Children.OfType<Border>().First(r=>r.ToolTip is ToolTip);
                var headings=deckView.Rows.Children.OfType<DockPanel>()
                    .Where(h=>h.Children.OfType<GoddessNames>().Any()).ToArray();
                Expect(headings.Length==2 && headings.All(h=>h.Children[0] is Button b && DockPanel.GetDock(b)==Dock.Right && b.Style==window.FindResource("ExportLink")) &&
                    headings.Select(h=>h.Children.OfType<GoddessNames>().Single().Combo).SequenceEqual(new[]{chosen.Mine,chosen.Opponent}),
                    "both deck headings dock the export link on the right");
                var stats=Control<GameStatisticsView>("GameStats");
                await Until(()=>stats.Rankings.Visibility==Visibility.Visible && stats.Mine.Children.Count>0);
                var actualStats=ReplayAnalyzer.Shared.Analyze(chosen);
                var statMetrics=new[]{CardMetric.Life,CardMetric.Aura,CardMetric.Uses,CardMetric.Covers};
                for (int i=0;i<statMetrics.Length;i++)
                {
                    stats.Metrics.SelectedIndex=i;
                    foreach (var side in new[]{CardSide.Mine,CardSide.Opponent})
                    {
                        var ranking=actualStats.Totals.Rank(side,statMetrics[i]).ToArray();
                        var column=side==CardSide.Mine ? stats.Mine : stats.Opponent;
                        var strips=column.Children.OfType<Border>().ToArray();
                        Expect(strips.Length==ranking.Length,"all ranked cards visible in "+side+" "+statMetrics[i]);
                        if (ranking.Length==0) Expect(column.Children.OfType<TextBlock>().Single().Text==L.T("noStatRecord"),"empty ranking");
                        for (int j=0;j<strips.Length;j++)
                        {
                            var layout=(DockPanel)strips[j].Child;
                            var caption=(DockPanel)layout.Children.OfType<Border>().Single().Child;
                            var value=caption.Children.OfType<ContentControl>().Single(t=>DockPanel.GetDock(t)==Dock.Right);
                            var title=caption.Children.OfType<TextBlock>().Last();
                            Expect(title.Text==CardCatalog.Title(ranking[j].CardKey) && title.TextTrimming==TextTrimming.CharacterEllipsis &&
                                Equals(value.Content,ranking[j].Value(statMetrics[i]).ToString()) && value.Height==22 && value.MinWidth==28 &&
                                value.Background.ToString()=="#FFE1F3F3" && value.Foreground==window.FindResource("DeepTeal"),
                                "ranked strip title and right-aligned metric in the statistics palette");
                        }
                    }
                }
                Expect(row.Height==32 && row.Child is DockPanel strip && strip.Children.OfType<Border>().Single().Background is System.Windows.Media.ImageBrush art &&
                    art.Viewbox==new Rect(1d/6,0.25,5d/6,0.75) && art.AlignmentY==System.Windows.Media.AlignmentY.Top &&
                    strip.Children.OfType<Image>().Single() is { Width:32, Height:32, Source:not null } &&
                    strip.Children.OfType<Border>().Single().Child is DockPanel titlePanel &&
                    titlePanel.Children[titlePanel.Children.Count-1] is TextBlock { TextTrimming: TextTrimming.CharacterEllipsis },
                    "single-line strip uses the requested artwork crop and truncates long names");
                var badges=deckView.Rows.Children.OfType<Border>()
                    .SelectMany(r=>Descendants(r).OfType<System.Windows.Shapes.Ellipse>()).ToArray();
                Expect(badges.All(b=>b.Width==12 && b.Height==12) && badges.Any(b=>b.Fill is System.Windows.Media.SolidColorBrush) &&
                    badges.Any(b=>b.Fill is System.Windows.Media.LinearGradientBrush split &&
                        split.GradientStops.Count==2 && split.GradientStops.All(stop=>stop.Offset==0.5) &&
                        split.StartPoint.X<0.07 && split.StartPoint.Y==0.25 && split.EndPoint.X>0.93 && split.EndPoint.Y==0.75),
                    "single-color and 1-to-7 split badges render inside deck rows");
                static (System.Windows.Shapes.Ellipse Mark,int Count)[] Counts(DockPanel heading) =>
                    heading.Children.OfType<WrapPanel>().Single().Children.OfType<StackPanel>()
                        .Select(pair=>((System.Windows.Shapes.Ellipse)pair.Children[0],int.Parse(((TextBlock)pair.Children[1]).Text))).ToArray();
                var selectedDecks=ReplayDeckReader.Read(chosen);
                foreach (CardSide? side in new CardSide?[]{CardSide.Mine,CardSide.Opponent,null})
                {
                    var image=DeckExport.Render(deckView,chosen,selectedDecks,installed,side);
                    var file=Path.Combine(data,$"deck-{side}.jpg");
                    DeckExport.SaveJpeg(file,image);
                    using var input=File.OpenRead(file);
                    var jpg=new System.Windows.Media.Imaging.JpegBitmapDecoder(input,System.Windows.Media.Imaging.BitmapCreateOptions.None,
                        System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
                    Expect(jpg.PixelWidth==(side.HasValue?840:1664) && jpg.PixelHeight==image.PixelHeight && jpg.PixelHeight>640,
                        "complete JPEG export "+side);
                }
                var expectedCosts = new[]{selectedDecks.Mine,selectedDecks.Other}
                    .SelectMany(d=>d.Special.Select(key=>d.InitialCosts.TryGetValue(key,out var value) && value>=0 ? value.ToString() : "?")).ToArray();
                var visibleCosts = deckView.Rows.Children.OfType<Border>().SelectMany(row=>Descendants(row).OfType<TextBlock>())
                    .Where(label=>DockPanel.GetDock(label)==Dock.Right).Select(label=>label.Text);
                Expect(expectedCosts.Any(c=>int.TryParse(c,out _)) && visibleCosts.SequenceEqual(expectedCosts),
                    "special rows show both decks' initial costs on the right");
                var expectedSizes=new[]{selectedDecks.Mine.Normal.Length,selectedDecks.Mine.Special.Length,
                    selectedDecks.Other.Normal.Length,selectedDecks.Other.Special.Length};
                var sectionSizes=deckView.Rows.Children.OfType<DockPanel>().Where(h=>h.Children.OfType<WrapPanel>().Any())
                    .Select(h=>Counts(h).Sum(p=>p.Count));
                Expect(sectionSizes.SequenceEqual(expectedSizes),"both players' normal and special type counts match their lists");
                var countExample = new DeckPanel();
                var exampleDeck = new Deck([..Enumerable.Repeat("na_01_yurina_o_n_1",4),
                    ..Enumerable.Repeat("na_01_yurina_o_n_4",2),"#unknown"],[],"complete");
                countExample.Display(chosen,new MatchDecks(exampleDeck,exampleDeck),new CommonsImageResolver());
                var summary=Counts(countExample.Rows.Children.OfType<DockPanel>().First(h=>h.Children.OfType<WrapPanel>().Any()));
                Expect(summary.Length==3 && summary[0] is { Count:4, Mark.Fill:System.Windows.Media.SolidColorBrush } &&
                    summary[1] is { Count:2, Mark.Fill:System.Windows.Media.LinearGradientBrush } &&
                    summary[2] is { Count:1, Mark.Fill:null, Mark.Stroke:not null },"hybrids count once and unidentified cards use a hollow marker");
                foreach (var header in headings.Select(h=>h.Children.OfType<GoddessNames>().Single()))
                {
                    var names = header.Inlines.OfType<System.Windows.Documents.InlineUIContainer>()
                        .Select(inline=>((StackPanel)inline.Child).Children.OfType<TextBlock>().Single());
                    Expect(header.Background==window.FindResource("Primary") && names.All(name=>name.Foreground.ToString()=="#FF000000" && name.Effect==null && name.FontWeight==FontWeights.Bold),
                        "deck header uses primary background and bold black names without shadows");
                }
                var preview=(ToolTip)row.ToolTip;
                preview.IsOpen=true;
                await Until(()=>preview.Content is StackPanel panel && panel.Children.OfType<Image>().Any());
                gameList.SelectedItem = gameList.Items.Cast<Game>().First(g=>g.Hash!=chosen.Hash);
                Expect(!preview.IsOpen,"changing matches dismisses card preview");
                gameList.SelectedItem=chosen;
                window.Configure(new AppSettings(Zoom:75));
                await Task.Delay(150);
                var reduced=window.RenderSize;
                window.Configure(new AppSettings(Zoom:200));
                await Task.Delay(150);
                Expect(window.ActualWidth>=reduced.Width && window.ActualHeight>=reduced.Height &&
                    (window.ActualWidth>reduced.Width || window.ActualHeight>reduced.Height || reduced.Width>=WindowZoom.PreviewBounds(window).Width-2),
                    "ordinary window grows with zoom up to the monitor work area");
                window.UpdateLayout();
                Expect(stats.Metrics.SelectedIndex==3 && stats.Metrics.ActualWidth>0 &&
                    Control<ListBox>("Opponents").ActualHeight>0,"metric preserved and matchups visible at 200 percent zoom");
                foreach(var lang in new[]{"en","ja","ko"})
                {
                    window.Configure(new AppSettings(lang,lang=="en"?200:75));
                    var days=Enumerable.Range(0,3).Select(n=>chosen.RelativeDate(chosen.Time.Date.AddDays(n)));
                    Expect(days.SequenceEqual(lang switch { "ko"=>new[]{"0일 전","1일 전","2일 전"}, "ja"=>new[]{"0日前","1日前","2日前"},
                        _=>new[]{"0 days ago","1 day ago","2 days ago"} }),"relative day labels "+lang);
                    Expect(((Game)gameList.SelectedItem).Hash==chosen.Hash && window.Title==L.T("title"),"language and zoom preserve selection: "+lang);
                }
                var maximize=Control<Button>("MaximizeButton");
                maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>window.WindowState==WindowState.Maximized);
                window.Configure(new AppSettings(Zoom:100));
                Expect(window.WindowState==WindowState.Maximized,"zoom preserves maximized state");
                maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>window.WindowState==WindowState.Normal);
                window.Configure(new AppSettings("ko",75));
                Expect(AppSettings.Load(data).Zoom==75 && CardCatalog.Title("na_01_yurina_o_n_1")=="참","settings and localized card catalog");
                Expect(CardCatalog.Title("na_02_saine_o_n_7")=="무음벽" && CardCatalog.Title("na_00_hajimari_a_n_2")=="옆구리 베기",
                    "Korean card names come from the matching CARD table entries");
                Expect(decks.SelectMany(d=>new[]{d.Mine,d.Other}).SelectMany(d=>d.Normal.Concat(d.Special))
                    .All(id=>CardCatalog.Title(id)!=id),"all observed deck cards have Korean titles");
                var options=new OptionsWindow(AppSettings.Load(data),v=>window.Configure(v)) {Owner=window,ShowInTaskbar=false,Opacity=0};
                options.Show();
                ((ComboBox)options.FindName("Languages")).SelectedIndex=2;
                ((ComboBox)options.FindName("Scales")).SelectedIndex=7;
                Expect(options.Title=="Options" && AppSettings.Load(data) is { Language:"en",Zoom:200 },"options controls apply and persist");
                Expect(window.AssetStatus.Text==L.T("imagesReady") && ((TextBlock)options.FindName("DownloadInfo")).Text==window.AssetStatus.Text,
                    "navigation and options share the localized image status");
                options.Close();
                var imageDir=Directory.CreateDirectory(Path.Combine(data,"images")).FullName;
                var gameDeck=ReplayDeckReader.Read(chosen);
                string png=Path.Combine(imageDir,gameDeck.Mine.Normal[0]+".png");
                var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create((System.Windows.Media.Imaging.BitmapSource)window.Icon));
                using(var output=File.Create(png)) encoder.Save(output);
                window.Configure(new AppSettings(Images:imageDir));
                await Until(()=>Control<DeckPanel>("DeckView").Rows.Children.OfType<Border>().Any(row=>row.Child is DockPanel strip && strip.Children.OfType<Border>().Single().Background is System.Windows.Media.ImageBrush));
                Expect(CommonsImageResolver.Scan(imageDir).Find(gameDeck.Mine.Normal[0])==png,"exact card thumbnail from local folder");
                window.Configure(new AppSettings());
                Expect(lib.Import([first.Source, first.Source]).Length == 0 && lib.Scan().Games.Length == 3, "manual import deduplicated against Steam and another import");
                string watched = Path.Combine(data, "watched");
                Directory.CreateDirectory(watched);
                lib.SetFolder(watched);
                Expect(new ReplayLibrary(data).Scan().Games.Length == 1, "imports and selected directory survive restart");
                window.Close();
                var next = new MainWindow(client) { Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
                next.Show();
                try
                {
                    var recent = (ListBox)next.FindName("History");
                    await Until(() => recent.Items.Count == 1);
                    Expect(archive.Requests==1,"cached images work on restart without network");
                    using(var brokenHandler=new ArchiveServer(["na_01_yurina_o_n_1"]))
                    using(var retryClient=new System.Net.Http.HttpClient(brokenHandler))
                    {
                        var retryInstall=new CommonsInstaller(Path.Combine(data,"retry"),retryClient);
                        var valid=brokenHandler.Archive;
                        brokenHandler.Archive=[1,2,3];
                        try { await retryInstall.Install(new Progress<long>(),default); throw new Exception("Broken ZIP accepted"); }
                        catch(InvalidDataException) { Expect(!retryInstall.Ready,"failed ZIP leaves no installed cache"); }
                        brokenHandler.Archive=valid;
                        await retryInstall.Install(new Progress<long>(),default);
                        Expect(retryInstall.Ready,"retry installs a valid archive");
                    }
                    string pending = Path.Combine(watched, "writing.reply");
                    using (var stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        stream.WriteByte(0x80);
                        Expect(lib.Scan().Errors.Any(error=>error.Contains("writing.reply")),"locked replay is skipped");
                        stream.Position = 0;
                        stream.Write(File.ReadAllBytes(initial.Games.First(g=>g.MyCandidates!=first.MyCandidates).Source));
                    }
                    await Until(() => recent.Items.Count == 2);
                    File.WriteAllBytes(Path.Combine(watched, "broken.reply"), [0xc1]);
                    Expect(((Game)((ListBox)next.FindName("Opponents")).SelectedItem).Hash==first.Hash, "rescan preserves the selected replay");
                    Expect(recent.Items.Count == 2 && lib.Scan().Errors.Any(s => s.Contains("broken.reply")), "automatic refresh, retry and isolated corrupt file");
                }
                finally { next.Close(); }
            }
            catch (Exception e) { Console.Error.WriteLine(e); exit = 1; }
            finally { app.Shutdown(); }
        };
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        app.Run(window);
        return exit;
    }
}
