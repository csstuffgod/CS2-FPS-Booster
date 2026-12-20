using System.Windows.Media;
using System.Windows.Input;

namespace FramePilot;

public sealed class RunGraph : FrameworkElement
{
    private IReadOnlyList<int> values = [];
    private int target;
    private int cursor = -1;

    internal void Set(IReadOnlyList<int> seconds, int goal)
    {
        values=seconds;
        target=goal;
        cursor=-1;
        ToolTip=null;
        System.Windows.Controls.ToolTipService.SetInitialShowDelay(this,120);
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (values.Count==0 || ActualWidth<=0) return;
        int index=Math.Clamp((int)(e.GetPosition(this).X*values.Count/ActualWidth),0,values.Count-1);
        if (index==cursor) return;
        cursor=index;
        ToolTip=Lang.T($"{index}–{index+1} с   ·   {values[index]} FPS", $"{index}–{index+1} s   ·   {values[index]} FPS");
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        cursor=-1;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (values.Count==0 || ActualHeight<3 || ActualWidth<1) return;
        var baseFill=(Brush)FindResource("Base");
        var accent=(Brush)FindResource("Accent");
        var muted=(Brush)FindResource("Muted");
        var mark=(Brush)FindResource("Warning");
        var width=ActualWidth/values.Count;
        double scale=(ActualHeight-2)/Math.Max(1,Math.Max(target,values.Max()));
        dc.DrawRectangle(baseFill,null,new Rect(RenderSize));
        double gap=Math.Min(width*.18,1.5);
        for (int i=0;i<values.Count;i++)
        {
            double height=Math.Max(1,values[i]*scale);
            dc.DrawRectangle(i==cursor?mark:values[i]>=target?accent:muted,null,
                new Rect(i*width+gap/2,ActualHeight-height,width-gap,height));
        }
        double y=ActualHeight-target*scale;
        dc.DrawLine(new Pen(accent,1) { DashStyle=DashStyles.Dash },new Point(0,y),new Point(ActualWidth,y));
    }
}
