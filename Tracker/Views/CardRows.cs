using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
namespace Furuyoni;
internal sealed class CardRows(FrameworkElement host,bool showStatistics=false)
{
    ToolTip? openPreview;
    object FindResource(string key) => host.FindResource(key);
    internal void ClosePreview()
    {
        if (openPreview!=null) openPreview.IsOpen=false;
    }

    internal Border Create(string card, CardType? type, string? value, CommonsImageResolver images,
        Dictionary<string,ImageSource?> portraits,bool preview)
    {
        string title = CardCatalog.Title(card);
        var row = new Border { Style=(Style)FindResource("CardStrip"), ToolTip=title };
        var cardTitle = new TextBlock { Text=title, Style=(Style)FindResource("CardTitle") };
        var layout = new DockPanel();
        row.Child = layout;
        var icon = new Image { Width=32, Height=32, Stretch=Stretch.Uniform };
        if (images.Portrait(card) is string portraitPath)
        {
            if (!portraits.TryGetValue(portraitPath,out var source))
            {
                try
                {
                    using var input = File.OpenRead(portraitPath);
                    source = BitmapFrame.Create(input,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                    source.Freeze();
                }
                catch(Exception e) when(ReplayLibrary.Recoverable(e)||e is NotSupportedException or FormatException) { }
                portraits[portraitPath] = source;
            }
            icon.Source = source;
        }
        layout.Children.Add(icon);
        var caption = new DockPanel { Background=(Brush)FindResource("CardShade") };
        var marker = TypeMarker(type);
        marker.Margin = new Thickness(8,0,0,0);
        caption.Children.Add(marker);
        if (value!=null)
        {
            FrameworkElement badge = showStatistics
                ? new ContentControl { Style=(Style)FindResource("StatisticValue"), Content=value }
                : new TextBlock { Style=(Style)FindResource("CardValue"), Text=value };
            DockPanel.SetDock(badge,Dock.Right);
            caption.Children.Add(badge);
        }
        caption.Children.Add(cardTitle);
        var strip = new Border { Child=caption };
        layout.Children.Add(strip);
        if (images.Find(card,out var imageKey) is string path)
        {
            try
            {
                using var stream = File.OpenRead(path);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = 720;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                var art = new ImageBrush(bitmap)
                {
                    ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,
                    Viewbox=new Rect(1d/6, 0.25, 5d/6, 0.75),
                    Stretch=Stretch.UniformToFill,
                    AlignmentX=AlignmentX.Left,
                    AlignmentY=AlignmentY.Top
                };
                art.Freeze();
                strip.Background = art;
                if (preview) AttachPreview(row, card, imageKey, path);
            }
            catch(Exception e) when(ReplayLibrary.Recoverable(e)||e is NotSupportedException or FormatException) { }
        }
        return row;
    }
    internal System.Windows.Shapes.Ellipse TypeMarker(CardType? type) => new()
    {
        Width=12, Height=12, VerticalAlignment=VerticalAlignment.Center, Fill=TypeBrush(type), IsHitTestVisible=false
    };
    Brush? TypeBrush(CardType? type)
    {
        if (type is not {} card) return null;
        string primary = card.Main switch
        {
            MainCardType.Attack => "AttackTypeColor", MainCardType.Action => "ActionTypeColor",
            MainCardType.Enchantment => "EnchantmentTypeColor", _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        var main = (Color)FindResource(primary);
        if (card.Sub==SubCardType.None) return new SolidColorBrush(main);
        var sub = (Color)FindResource(card.Sub==SubCardType.Response ? "ResponseTypeColor" : "FullPowerTypeColor");
        // Two stops at the midpoint make a sharp 1-to-7 o'clock diameter.
        var split = new LinearGradientBrush { StartPoint=new Point(0.0669873,0.25), EndPoint=new Point(0.9330127,0.75) };
        split.GradientStops.Add(new GradientStop(main,0.5));
        split.GradientStops.Add(new GradientStop(sub,0.5));
        split.Freeze();
        return split;
    }
    void AttachPreview(FrameworkElement row, string card, string imageKey, string path)
    {
        var tip = new ToolTip { Placement = PlacementMode.Left, PlacementTarget = row, Padding = new Thickness(8) };
        row.ToolTip = tip;
        ToolTipService.SetInitialShowDelay(row, 250);
        ToolTipService.SetShowDuration(row, int.MaxValue);
        tip.Opened += (_, _) =>
        {
            openPreview = tip;
            var title = CardCatalog.Title(card);
            if (imageKey != card) title += "\n"+L.T("otherArtwork")+" · "+imageKey;
            tip.Content = title + "  ·  " + card;
            var bounds = WindowZoom.PreviewBounds(row);
            double scale = (Window.GetWindow(row) as MainWindow)?.Root.LayoutTransform.Value.M11 ?? 1;
            double width = Math.Min(320 * scale, bounds.Width * 0.8);
            try
            {
                using var stream = File.OpenRead(path);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = (int)Math.Ceiling(width * VisualTreeHelper.GetDpi(row).DpiScaleX);
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                var panel = new StackPanel { MaxWidth = width };
                panel.Children.Add(new Image { Source = bitmap, Width = width, MaxHeight = bounds.Height * 0.75, Stretch = Stretch.Uniform });
                panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new(0,5,0,0) });
                tip.Content = panel;
            }
            catch (Exception e) when (ReplayLibrary.Recoverable(e) || e is NotSupportedException or FormatException) { }
        };
        tip.Closed += (_, _) =>
        {
            tip.Content = null;
            if (openPreview == tip) openPreview = null;
        };
    }
}
