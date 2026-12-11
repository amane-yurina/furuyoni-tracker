using System.Windows;
using System.Windows.Media;

namespace Furuyoni;

public sealed class WinRateRing : FrameworkElement
{
    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(
        nameof(Fraction), typeof(double), typeof(WinRateRing),
        new FrameworkPropertyMetadata(-1d, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Fraction
    {
        get => (double)GetValue(FractionProperty);
        set => SetValue(FractionProperty,value);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        const double radius=8, thickness=4;
        var center=new Point(10,10);
        var track=Fraction<0 ? "Neutral" : Fraction>=1 ? "Primary" : "Complementary";
        drawing.DrawEllipse(null,new Pen((Brush)FindResource(track),thickness),center,radius,radius);
        if (Fraction<=0 || Fraction>=1) return;
        double angle=2*Math.PI*Fraction;
        var end=new Point(center.X+radius*Math.Sin(angle),center.Y-radius*Math.Cos(angle));
        var arc=new StreamGeometry();
        using (var path=arc.Open())
        {
            path.BeginFigure(new Point(center.X,center.Y-radius),false,false);
            path.ArcTo(end,new Size(radius,radius),0,Fraction>0.5,SweepDirection.Clockwise,true,false);
        }
        drawing.DrawGeometry(null,new Pen((Brush)FindResource("Primary"),thickness),arc);
    }
}
