using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
namespace Furuyoni;
public partial class DeckPanel : UserControl
{
    readonly CardRows cardRows;
    public DeckPanel()
    {
        InitializeComponent();
        cardRows=new CardRows(this);
    }
    internal void Clear() => Message(L.T("noGames"));
    void ClearRows()
    {
        cardRows.ClosePreview();
        Rows.Children.Clear();
    }
    internal void Message(string text)
    {
        ClearRows();
        Rows.Children.Add(new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap});
    }
    internal void Display(Game game, MatchDecks decks,CommonsImageResolver images)
    {
        ClearRows();
        AddSide(CardSide.Mine,game.Mine,decks.Mine);
        AddSide(CardSide.Opponent,game.Opponent,decks.Other);
        void AddSide(CardSide side,string combo,Deck deck)
        {
            var button=new Button { Content="📤 "+L.T("export"), Style=(Style)FindResource("ExportLink") };
            button.Click+=(_,_)=>ExportRequested?.Invoke(button,game,side);
            PopulateDeck(Rows,combo,deck,images,button);
        }
    }

    internal event Action<Button,Game,CardSide?>? ExportRequested;

    internal void PopulateDeck(StackPanel target,string combo,Deck deck,CommonsImageResolver images,Button? exportButton=null,string? banned=null)
    {
        var portraits=new Dictionary<string,ImageSource?>();
        var heading=new DockPanel { Background=(Brush)FindResource("Primary"), Margin=new(0,target.Children.Count==0?0:10,0,1) };
        if (exportButton!=null)
        {
            DockPanel.SetDock(exportButton,Dock.Right);
            heading.Children.Add(exportButton);
        }
        heading.Children.Add(new GoddessNames { Combo=banned==null ? combo : $"{combo},{banned}", Active=combo, Style=(Style)FindResource("DeckHeading") });
        target.Children.Add(heading);
        if (deck.Status is "unknown" or "partial")
            target.Children.Add(new TextBlock {Text=L.T(deck.Status),TextWrapping=TextWrapping.Wrap});
        Group(L.T("normal"),deck.Normal,deck);
        Group(L.T("special"),deck.Special,deck,showCost:true);
        if(deck.Unclassified is {Length:>0} others) Group(L.T("unknown"),others,deck,showCounts:false);

        void Group(string label,string[] cards,Deck deck,bool showCounts=true,bool showCost=false)
        {
            var heading = new DockPanel { Margin=new(0,4,0,2) };
            heading.Children.Add(new TextBlock { Text=label, Foreground=(Brush)FindResource("DeepTeal"), FontWeight=FontWeights.Bold });
            if (showCounts)
            {
                var counts = new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };
                var groups = cards.GroupBy(deck.TypeOf).OrderBy(g=>g.Key==null)
                    .ThenBy(g=>g.Key?.Main).ThenBy(g=>g.Key?.Sub);
                foreach (var group in groups)
                {
                    var pair = new StackPanel { Orientation=Orientation.Horizontal, Margin=new(6,0,0,0) };
                    var marker = cardRows.TypeMarker(group.Key);
                    if (group.Key==null) marker.Stroke=(Brush)FindResource("Muted");
                    pair.Children.Add(marker);
                    pair.Children.Add(new TextBlock { Text=group.Count().ToString(), Margin=new(3,0,0,0) });
                    counts.Children.Add(pair);
                }
                heading.Children.Add(counts);
            }
            target.Children.Add(heading);
            foreach(var card in cards)
            {
                string? costLabel=showCost ? deck.InitialCosts.TryGetValue(card,out var cost) && cost>=0 ? cost.ToString() : "?" : null;
                target.Children.Add(cardRows.Create(card,deck.TypeOf(card),costLabel,images,portraits,exportButton!=null));
            }
        }
    }
}
