using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Furuyoni;

public partial class MainWindow
{
    void ExportMatch(object sender,RoutedEventArgs e)
    {
        if (sender is Button { DataContext:Game game } button) OpenExportMenu(button,game,null);
        e.Handled=true;
    }

    void OpenExportMenu(Button button,Game game,CardSide? side)
    {
        var menu=new ContextMenu { PlacementTarget=button, Placement=PlacementMode.Bottom };
        var copy=new MenuItem { Header=L.T("copyImage") };
        var save=new MenuItem { Header=L.T("saveJpeg") };
        copy.Click+=async (_,_)=>await ExportGame(game,side,false);
        save.Click+=async (_,_)=>await ExportGame(game,side,true);
        menu.Items.Add(copy);
        menu.Items.Add(save);
        menu.IsOpen=true;
    }

    async Task ExportGame(Game game,CardSide? side,bool save)
    {
        try
        {
            string? path=null;
            if (save)
            {
                var dialog=new SaveFileDialog
                {
                    Filter="JPEG (*.jpg;*.jpeg)|*.jpg;*.jpeg", DefaultExt=".jpg",
                    FileName=$"Furuyoni_{game.Time:yyyy-MM-dd_HHmmss}_{side?.ToString() ?? "Match"}.jpg"
                };
                if (dialog.ShowDialog(this)!=true) return;
                path=dialog.FileName;
            }
            var match=await GetDecks(game);
            if (closed) return;
            var image=DeckExport.Render(DeckView,game,match,images,side);
            if (path!=null) await Task.Run(()=>DeckExport.SaveJpeg(path,image));
            else
            {
                using var png=new MemoryStream();
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                encoder.Save(png);
                png.Position=0;
                var content=new DataObject();
                content.SetImage(image);
                content.SetData("PNG",png);
                Clipboard.SetDataObject(content,true);
            }
        }
        catch (Exception ex) when (ReplayLibrary.Recoverable(ex) || ex is ExternalException or InvalidOperationException or NotSupportedException)
        {
            if (!closed) MessageBox.Show(this,ex.Message,L.T("failed"));
        }
    }
}
