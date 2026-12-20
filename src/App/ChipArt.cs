using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace FramePilot;

// Static board drawing with one short scan pass on an actual request.
internal sealed class ChipArt : Grid
{
    readonly TranslateTransform position = new();
    public ChipArt()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        var art = new DrawingGroup();
        using (var dc = art.Open())
        {
            static SolidColorBrush Ink(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
            void Line(Point a, Point b, Brush color, double w = 1) => dc.DrawLine(new Pen(color, w),a,b);
            var wire = Ink("#20513D");
            var glow = Ink("#76FF88");
            var secondary = Ink("#3AB773");
            var dark = Ink("#0A211A");
            var fade = new RadialGradientBrush(Ink("#234F33").Color,Ink("#00132017").Color);
            dc.DrawRectangle(fade, null, new Rect(0,0,396,244));
            for (int x=4;x<396;x+=12)
                for (int y=6;y<244;y+=12)
                    dc.DrawRectangle(wire,null,new Rect(x,y,1.2,1.2));
            Point P(double x,double y,double z) => new(198+(x-y)*1.18,143+(x+y)*.59-z);
            void Poly(Brush fill, Brush stroke, double thickness, params Point[] pts)
            {
                var g = new StreamGeometry();
                using (var ctx=g.Open())
                {
                    ctx.BeginFigure(pts[0],true,true);
                    ctx.PolyLineTo(pts[1..],true,true);
                }
                dc.DrawGeometry(fill,new Pen(stroke,thickness),g);
            }
            for (int a=0;a<4;a++)
            {
                Point Map(double x,double y,double z) => a switch {0=>P(x,y,z),1=>P(-y,x,z),2=>P(-x,-y,z),_=>P(y,-x,z)};
                for(int i=-7;i<=7;i++)
                {
                    int k = Math.Abs(i);
                    var clr = i%5==0 ? secondary : wire;
                    var start=Map(50,6*i,0);
                    var bend=Map(64+3*(k%4),6*i,0);
                    var via=Map(89+3*(k%4),6*i+(i>0?-1:1)*25,0);
                    var end=Map(112+(k*17+a*13)%67,6*i+(i>0?-1:1)*25,0);
                    Line(start,bend,clr); Line(bend,via,clr); Line(via,end,clr);
                    dc.DrawEllipse(i%3==0 ? glow : dark,new Pen(clr,1),end,2,2);
                }
            }
            void Layer(double d,double z,double depth,Brush face,Brush edge)
            {
                Poly(Ink("#0B291E"),edge,1,P(-d,d,z),P(d,d,z),P(d,d,z-depth),P(-d,d,z-depth));
                Poly(Ink("#103B28"),edge,1,P(d,-d,z),P(d,d,z),P(d,d,z-depth),P(d,-d,z-depth));
                Poly(face,edge,1.3,P(-d,-d,z),P(d,-d,z),P(d,d,z),P(-d,d,z));
            }
            Layer(52,10,9,dark,secondary);
            for (int n=-47;n<=47;n+=5)
            {
                Line(P(n,52,8),P(n,52,3),glow,1.6);
                Line(P(52,n,8),P(52,n,3),glow,1.6);
            }
            Layer(48,22,6,Ink("#09251C"),secondary);
            Layer(43,34,7,Ink("#155A32"),glow);
            for(int i=-38;i<40;i+=4)
            {
                Line(P(i,-42,34),P(i,42,34),wire);
                Line(P(-42,i,34),P(42,i,34),wire);
            }
            Layer(34,38,3,Ink("#0A1914"),glow);
            Poly(glow,glow,1,P(-9,-23,39),P(10,-23,39),P(1,-4,39),P(18,-4,39),P(-6,26,39),P(-1,5,39),P(-16,5,39));
            for(int i=0;i<4;i++)
            {
                int x=i%2==0?13:383, y=i<2?20:224;
                Line(new(x-4,y),new(x+4,y),secondary);
                Line(new(x,y-4),new(x,y+4),secondary);
            }
        }
        art.Freeze();
        var sheet=new Grid{Width=396,Height=244,ClipToBounds=true};
        sheet.Children.Add(new Image{Source=new DrawingImage(art)});
        sheet.Children.Add(new Rectangle{Height=2,Fill=new LinearGradientBrush(new GradientStopCollection{
            new(Colors.Transparent,0),new(Color.FromRgb(120,255,143),.5),new(Colors.Transparent,1)},0),
            VerticalAlignment=VerticalAlignment.Top,RenderTransform=position});
        position.Y = -4;
        Children.Add(new Viewbox { Child=sheet, Stretch=Stretch.Uniform });
    }

    public void Sweep()
    {
        if (SystemParameters.ClientAreaAnimation)
            position.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(-4,248,TimeSpan.FromSeconds(.9))
                {FillBehavior=FillBehavior.Stop, EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseInOut}});
    }
}
