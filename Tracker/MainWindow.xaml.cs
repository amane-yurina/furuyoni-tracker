using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using Microsoft.Win32;

namespace Furuyoni;
public partial class MainWindow : Window
{
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(5) };
    readonly SemaphoreSlim loading = new(1, 1);
    readonly ReplayLibrary library;
    readonly WindowZoom zoomSize;
    Snapshot snapshot = new([], []);
    DateTime displayedDate=DateTime.Today;
    bool updating = true, firstScan = true, closed;
    static readonly HttpClient Network = new();
    readonly CommonsInstaller installer;
    readonly CancellationTokenSource lifetime = new();
    public MainWindow() : this(Network,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads","furuyoni_commons_re.zip"),new SupabaseReplayUploader(Network)) { }
    internal MainWindow(HttpClient client,string? localArchive=null,IReplayUploader? replayUploader=null)
    {
        InitializeComponent();
        DeckView.ExportRequested+=OpenExportMenu;
        zoomSize = new(this);
        dataDir = Environment.GetEnvironmentVariable("FURUYONI_TRACKER_DATA") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FuruyoniTracker");
        installer = new(dataDir,client,localArchive);
        library = new(dataDir);
        if (replayUploader is { PrivacyPolicyUri.IsAbsoluteUri: true } &&
            replayUploader.PrivacyPolicyUri.Scheme == Uri.UriSchemeHttps)
            replaySharing = new(dataDir, replayUploader);
        settings=AppSettings.Load(dataDir);
        Configure(settings,true);

        PreviewKeyDown+=(_,e)=> { if(ZoomKey(e,settings.Zoom) is int zoom) Configure(settings with {Zoom=zoom}); };
        updating = false;
        timer.Tick += async (_, _) => { if (loading.CurrentCount > 0) await Load(); };
    }
    async void OnLoaded(object sender, RoutedEventArgs e) {
        if (settings.Images.Length == 0) _ = EnsureImages();
        await Load();
        if (closed) return;
        if (replaySharing != null && settings.ShareReplays == null) PromptForReplaySharing(this);
        if (!closed) timer.Start();
    }
    void OnClosed(object? sender, EventArgs e) { closed = true; replaySharing?.Pause(); lifetime.Cancel(); timer.Stop(); }
    async Task Load(string[]? imports = null, string? folder = null)
    {
        await loading.WaitAsync();
        try
        {
            var result = await Task.Run(() =>
            {
                if (folder != null) library.SetFolder(folder);
                var errors = imports == null ? Array.Empty<string>() : library.Import(imports);
                return (next: library.Scan(), errors);
            });
            if (closed) return;
            var changed = firstScan || !snapshot.Games.SequenceEqual(result.next.Games);
            firstScan = false;
            snapshot = result.next;
            ScheduleReplaySharing();
            if (changed || displayedDate!=DateTime.Today) UpdateFilter();
            displayedDate=DateTime.Today;
            if (result.errors.Length > 0) MessageBox.Show(this, string.Join("\n", result.errors), L.T("importResult"));
        }
        catch (Exception e) when (ReplayLibrary.Recoverable(e)) {
            if (!closed && (imports != null || folder != null)) MessageBox.Show(this,e.Message,L.T("failed"));
            else System.Diagnostics.Trace.TraceWarning(e.Message);
        }
        finally { loading.Release(); }
    }
    void UpdateFilter()
    {
        if (updating) return;
        var combinations=PlayedCombination.FromNewestFirst(snapshot.Games.Where(MatchesGoddesses));
        var previous=(History.SelectedItem as PlayedCombination)?.Key;
        var gameHash=(Opponents.SelectedItem as Game)?.Hash;
        updating=true;
        History.ItemsSource=combinations;
        History.SelectedItem=combinations.FirstOrDefault(row=>row.Key==previous) ?? combinations.FirstOrDefault();
        updating=false;
        EmptyHistory.Text=combinations.Length==0 ? L.T("noGames") : "";
        UpdateSelection(gameHash);
    }
    void SummaryResized(object sender,SizeChangedEventArgs e) =>
        SummaryPanel.RowDefinitions[0].MaxHeight = e.NewSize.Height * 0.7;

    void UpdateSelection(string? preferredHash=null)
    {
        var games=(History.SelectedItem as PlayedCombination)?.Games ?? [];
        updating=true;
        Opponents.ItemsSource=games;
        Opponents.SelectedItem=games.FirstOrDefault(game=>game.Hash==preferredHash) ?? games.FirstOrDefault();
        updating=false;
        if (Opponents.SelectedItem!=null) Opponents.ScrollIntoView(Opponents.SelectedItem);
        EmptyOpponents.Text=games.Length==0 ? L.T("noGames") : "";
        DisplaySelectedGame();
    }
    void DisplaySelectedGame()
    {
        GameStats.SelectGame(Opponents.SelectedItem as Game);
        ShowDeck();
    }
    void OpponentChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!updating) DisplaySelectedGame();
    }
    void HistoryChanged(object sender, SelectionChangedEventArgs e) { if (!updating) UpdateSelection(); }
    void Minimize(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    void ToggleMaximize(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }
    void CloseWindow(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);
    async void Refresh(object sender, RoutedEventArgs e) => await Load();
    async void PickFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = L.T("selectFolder") };
        if (dialog.ShowDialog(this) == true) await Load(folder: dialog.FolderName);
    }
    async void PickFiles(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Furuyoni (*.reply)|*.reply", Multiselect = true };
        if (dialog.ShowDialog(this) == true) await Load(imports: dialog.FileNames);
    }
    async void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) await Load(imports: paths);
    }
}
