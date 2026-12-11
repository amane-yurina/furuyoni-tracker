using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Furuyoni;
public partial class MainWindow
{
    readonly string dataDir;
    AppSettings settings=new();
    readonly Dictionary<string,MatchDecks> decks=[];
    CommonsImageResolver images=new();
    int request;
    internal static int? ZoomKey(KeyEventArgs e,int current)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control)==0) return null;
        int i=Array.IndexOf(AppSettings.Steps,current);
        int? next=e.Key switch {Key.OemPlus or Key.Add=>AppSettings.Steps[Math.Min(i+1,AppSettings.Steps.Length-1)],
            Key.OemMinus or Key.Subtract=>AppSettings.Steps[Math.Max(i-1,0)],Key.D0 or Key.NumPad0=>100,_=>null};
        if(next.HasValue) e.Handled=true;
        return next;
    }
    internal void Configure(AppSettings value,bool initial=false)
    {
        var previous=settings;
        settings=value;
        if(initial || previous.Language!=value.Language)
        {
            L.Set(value.DisplayLanguage);
            RefreshPortraits();
            UpdateFilter();
        }
        if(initial || previous.Images!=value.Images) LoadImages(ImageFolder);
        UpdateImageStatus();
        Root.LayoutTransform=new ScaleTransform(value.Zoom/100d,value.Zoom/100d);
        zoomSize.Set(value.Zoom);
        if(!initial) try { value.Save(dataDir); }
        catch(Exception e) when(ReplayLibrary.Recoverable(e)) { MessageBox.Show(this,e.Message,L.T("failed")); }
    }
    async void LoadImages(string folder)
    {
        try {
            var index=await Task.Run(()=>CommonsImageResolver.Scan(folder,installer.Folder));
            await Dispatcher.InvokeAsync(()=> {
                if(ImageFolder!=folder || closed) return;
                images=index;
                GameStats.SetImages(index);
                RefreshPortraits();
                ShowDeck();
            });
        } catch(Exception e) when(ReplayLibrary.Recoverable(e)) { System.Diagnostics.Trace.TraceWarning(e.Message); }
    }
    void OpenOptions(object sender,RoutedEventArgs e)
    {
        var options = new OptionsWindow(settings, v => Configure(v), replaySharing == null ? null : ChangeReplaySharing)
            { Owner = this };
        options.ShowDialog();
    }
    async Task<MatchDecks> GetDecks(Game game)
    {
        if (decks.TryGetValue(game.Hash,out var match)) return match;
        match=await Task.Run(()=>ReplayDeckReader.Read(game));
        decks[game.Hash]=match;
        return match;
    }

    async void ShowDeck()
    {
        int ticket=++request;
        var game=Opponents.SelectedItem as Game;
        if (game == null)
        {
            DeckView.Clear();
            return;
        }
        DeckView.Message(L.T("load"));
        try
        {
            var match=await GetDecks(game);
            if(ticket==request && !closed)
            {
                GameStats.SetDecks(game,match);
                DeckView.Display(game,match,images);
            }
        } catch(Exception e) when(ReplayLibrary.Recoverable(e)) { if(ticket==request) DeckView.Message(L.T("failed")+" · "+e.Message); }
    }
}
