using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Furuyoni;

internal static class DeckExport
{
    internal static BitmapSource Render(DeckPanel panel,Game game,MatchDecks decks,CommonsImageResolver images,CardSide? side)
    {
        const double columnWidth=400;
        var body=new StackPanel();
        var root=new Border
        {
            Background=Brushes.White, Padding=new Thickness(10), Child=body,
            Width=side.HasValue ? columnWidth+20 : columnWidth*2+32
        };
        root.Resources[nameof(PortraitBrushes)]=new PortraitBrushes(images);
        TextBlock.SetFontFamily(root,panel.FontFamily);
        TextBlock.SetFontSize(root,panel.FontSize);
        TextBlock.SetForeground(root,(Brush)panel.FindResource("Ink"));
        var columns=new StackPanel { Orientation=Orientation.Horizontal };
        body.Children.Add(columns);
        if (side!=CardSide.Opponent) AddColumn(CardSide.Mine,game.Mine,decks.Mine);
        if (side!=CardSide.Mine) AddColumn(CardSide.Opponent,game.Opponent,decks.Other);
        var footer=new DockPanel { Margin=new Thickness(0,8,0,0) };
        body.Children.Add(footer);
        bool showOutcome=side==null && game.Result is (Outcome.Win or Outcome.Loss);
        if (showOutcome)
        {
            var outcome=new TextBlock { Text=L.T(game.Result==Outcome.Win ? "exportVictory" : "exportDefeat"),
                FontSize=16, FontWeight=FontWeights.Bold };
            DockPanel.SetDock(outcome,Dock.Left);
            footer.Children.Add(outcome);
        }
        footer.Children.Add(new TextBlock
        {
            Text="ふるよに再演コモンズ/BakaFire,TOKIAME", FontSize=11, Foreground=(Brush)panel.FindResource("Muted"),
            VerticalAlignment=VerticalAlignment.Bottom, TextAlignment=TextAlignment.Right
        });
        root.Measure(new Size(root.Width,double.PositiveInfinity));
        var size=new Size(root.Width,Math.Ceiling(root.DesiredSize.Height));
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        var result=new RenderTargetBitmap((int)size.Width*2,(int)size.Height*2,192,192,PixelFormats.Pbgra32);
        result.Render(root);
        result.Freeze();
        return result;

        void AddColumn(CardSide owner,string combo,Deck deck)
        {
            var column=new StackPanel { Width=columnWidth, Margin=new Thickness(columns.Children.Count==0?0:12,0,0,0) };
            columns.Children.Add(column);
            if (!side.HasValue) column.Children.Add(new TextBlock
            {
                Text=L.T(owner==CardSide.Mine?"mine":"other"), FontWeight=FontWeights.Bold, Margin=new Thickness(0,0,0,3)
            });
            var rows=new StackPanel();
            column.Children.Add(rows);
            string? banned=null;
            if (!side.HasValue && game.IsDraft)
            {
                string candidates=owner==CardSide.Mine ? game.MyCandidates : game.OpponentCandidates;
                banned=candidates.Split(',').Except(combo.Split(',')).Single();
            }
            panel.PopulateDeck(rows,combo,deck,images,banned:banned);
        }
    }

    internal static void SaveJpeg(string destination,BitmapSource image)
    {
        var temp=Path.Combine(Path.GetDirectoryName(destination)!,Path.GetRandomFileName());
        try
        {
            var encoder=new JpegBitmapEncoder { QualityLevel=92 };
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write)) encoder.Save(stream);
            File.Move(temp,destination,true);
        }
        finally { File.Delete(temp); }
    }
}
