using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Furuyoni;

public partial class GameStatisticsView : UserControl
{
    static readonly CardMetric[] metrics = [CardMetric.Life, CardMetric.Aura, CardMetric.Uses, CardMetric.Covers];
    readonly CardRows cardRows;
    MatchDecks? decks;
    CommonsImageResolver images = new();
    ReplayAnalysis? analysis;
    string? selectedHash;
    string status = "noGames";
    int request;

    public GameStatisticsView()
    {
        cardRows=new CardRows(this,showStatistics:true);
        InitializeComponent();
        Metrics.SelectedIndex=0;
        Render();
    }

    internal void SetImages(CommonsImageResolver index)
    {
        images=index;
        Render();
    }

    internal async void SelectGame(Game? game)
    {
        if (selectedHash==game?.Hash && status!="failed") { Render(); return; }
        int ticket=++request;
        selectedHash=game?.Hash;
        analysis=null;
        decks=null;
        status=game==null ? "noGames" : "load";
        Render();
        if (game==null) return;
        try
        {
            var result=await Task.Run(()=>ReplayAnalyzer.Shared.Analyze(game));
            if (ticket!=request) return;
            analysis=result;
        }
        catch (Exception ex) when (ReplayLibrary.Recoverable(ex))
        {
            if (ticket!=request) return;
            status="failed";
        }
        Render();
    }

    void TabsResized(object sender,SizeChangedEventArgs e)
    {
        if (Metrics.Template.FindName("TabGrid",Metrics) is UniformGrid grid)
            grid.Columns=e.NewSize.Width>=350 ? 4 : 2;
    }

    internal void SetDecks(Game game,MatchDecks match)
    {
        if (game.Hash!=selectedHash || ReferenceEquals(decks,match)) return;
        decks=match;
        Render();
    }

    void MetricChanged(object sender,SelectionChangedEventArgs e) => Render();

    void Render()
    {
        if (Rankings==null || Metrics.SelectedIndex<0) return;
        cardRows.ClosePreview();
        Mine.Children.Clear();
        Opponent.Children.Clear();
        StatusMessage.Visibility=analysis==null ? Visibility.Visible : Visibility.Collapsed;
        Rankings.Visibility=analysis!=null ? Visibility.Visible : Visibility.Collapsed;
        if (analysis==null)
        {
            StatusMessage.Text=L.T(status);
            return;
        }

        var metric=metrics[Metrics.SelectedIndex];
        var portraits=new Dictionary<string,ImageSource?>();
        AddRanking(Mine,CardSide.Mine,decks?.Mine);
        AddRanking(Opponent,CardSide.Opponent,decks?.Other);

        void AddRanking(StackPanel column,CardSide side,Deck? deck)
        {
            foreach (var card in analysis.Totals.Rank(side,metric))
            {
                var type=deck==null ? CardCatalog.PrintedType(card.CardKey) : deck.TypeOf(card.CardKey);
                column.Children.Add(cardRows.Create(card.CardKey,type,card.Value(metric).ToString(),images,portraits,true));
            }
            if (column.Children.Count==0)
                column.Children.Add(new TextBlock { Text=L.T("noStatRecord"), TextWrapping=TextWrapping.Wrap });
        }
    }
}
