using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Furuyoni;

internal sealed class PortraitBrushes(CommonsImageResolver images)
{
    readonly Dictionary<string,ImageBrush?> cache = new();

    internal ImageBrush? Find(int id)
    {
        if (id is <= 0 or >= 400 || images.GoddessPortrait(id) is not string file) return null;
        if (cache.TryGetValue(file,out var brush)) return brush;
        try
        {
            using var stream = File.OpenRead(file);
            var frame = BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            brush = new ImageBrush(frame) { Stretch=Stretch.UniformToFill };
            brush.Freeze();
        }
        catch(Exception e) when(ReplayLibrary.Recoverable(e)||e is NotSupportedException or FormatException) { }
        cache[file] = brush;
        return brush;
    }
}

public sealed class GoddessNames : TextBlock
{
    public static readonly DependencyProperty ComboProperty = DependencyProperty.Register(
        nameof(Combo),typeof(string),typeof(GoddessNames),new PropertyMetadata("",Changed));
    public static readonly DependencyProperty ActiveProperty = DependencyProperty.Register(
        nameof(Active),typeof(string),typeof(GoddessNames),new PropertyMetadata(null,Changed));
    public string? Active { get => (string?)GetValue(ActiveProperty); set => SetValue(ActiveProperty,value); }
    static readonly DependencyProperty PortraitsProperty = DependencyProperty.Register(
        "Portraits",typeof(PortraitBrushes),typeof(GoddessNames),new PropertyMetadata(null,Changed));
    public string Combo { get => (string)GetValue(ComboProperty); set => SetValue(ComboProperty,value); }

    public GoddessNames() => SetResourceReference(PortraitsProperty,nameof(PortraitBrushes));
    static void Changed(DependencyObject sender,DependencyPropertyChangedEventArgs args) => ((GoddessNames)sender).RenderNames();

    void RenderNames()
    {
        Inlines.Clear();
        string combo = Combo ?? "";
        AutomationProperties.SetName(this,Names.Display(combo));
        if (combo.Length == 0)
        {
            Inlines.Add(new Run(Names.Display(combo)));
            return;
        }
        var brushes = (PortraitBrushes?)GetValue(PortraitsProperty);
        var active = Active?.Split(',');
        foreach (string token in combo.Split(','))
        {
            if (Inlines.Count > 0) Inlines.Add(new Run(" · "));
            var pair = new StackPanel { Orientation=Orientation.Horizontal };
            bool benched = active != null && !active.Contains(token);
            if (int.TryParse(token,out int id) && brushes?.Find(id) is ImageBrush face)
            {
                var icon = new Grid { Width=19,Height=19,Margin=new(0,0,4,0),VerticalAlignment=VerticalAlignment.Center };
                icon.Children.Add(new Ellipse { Fill=face });
                if (benched) icon.Children.Add(new Ellipse { Fill=Brushes.Black,Opacity=0.58 });
                pair.Children.Add(icon);
            }
            pair.Children.Add(new TextBlock {Text=Names.Display(token),Opacity=benched ? 0.55 : 1,VerticalAlignment=VerticalAlignment.Center});
            Inlines.Add(new InlineUIContainer(pair) { BaselineAlignment=BaselineAlignment.Center });
        }
    }
}
