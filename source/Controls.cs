using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal static class Ink
{
    public static readonly Color Navy=Color.FromArgb(23,35,47),Teal=Color.FromArgb(7,108,103),
        Paper=Color.FromArgb(244,247,247),Muted=Color.FromArgb(84,101,111),Accent=Color.FromArgb(88,226,196);
    public static Font Font(float size,bool bold=false){return new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular);}
}
internal sealed class Dial:Control
{
    readonly string label,unit;
    readonly int home;
    int min,max;
    int value,dragStart,initial;
    public event EventHandler Changed;
    public bool CanAdjust {get{return min<max;}}
    public void SetLimits(int low,int high)
    {
        min=low;max=high;value=Math.Max(low,Math.Min(high,value));Invalidate();
    }
    public int Value {get{return value;}set{int v=Math.Max(min,Math.Min(max,value));if(v==this.value)return;this.value=v;Invalidate();if(Changed!=null)Changed(this,EventArgs.Empty);}}
    public Dial(string label,string unit,int min,int max,int home)
    {
        this.label=label;this.unit=unit;this.min=min;this.max=max;this.home=home;value=home;
        Dock=DockStyle.Fill;DoubleBuffered=true;TabStop=true;Cursor=Cursors.Hand;
        AccessibleRole=AccessibleRole.Dial;AccessibleName=label;Font=Ink.Font(10,true);
        Margin=new Padding(0,0,8,0);
    }
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);Focus();Capture=true;dragStart=e.Y-e.X;initial=value;}
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(Capture)Value=initial+(int)Math.Round((dragStart-e.Y+e.X)*(max-min)/175.0);}
    protected override void OnMouseUp(MouseEventArgs e){Capture=false;base.OnMouseUp(e);}
    protected override void OnMouseWheel(MouseEventArgs e){Value+=Math.Sign(e.Delta);base.OnMouseWheel(e);}
    protected override void OnDoubleClick(EventArgs e){Value=home;base.OnDoubleClick(e);}
    protected override bool IsInputKey(Keys k){return k==Keys.Left||k==Keys.Up||k==Keys.Right||k==Keys.Down||base.IsInputKey(k);}
    protected override void OnKeyDown(KeyEventArgs e)
    {if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Down)Value--;if(e.KeyCode==Keys.Right||e.KeyCode==Keys.Up)Value++;if(e.KeyCode==Keys.Home)Value=home;base.OnKeyDown(e);}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;g.Clear(Color.White);g.SmoothingMode=SmoothingMode.AntiAlias;
        int d=Math.Min(44,Height-16),x=10,y=(Height-d)/2;
        float angle=CanAdjust?135+270f*(Value-min)/(max-min):270f;
        using(var track=new Pen(Color.FromArgb(210,222,222),4))
        using(var active=new Pen(Ink.Teal,4))
        using(var face=new SolidBrush(Ink.Navy))
        {
            g.DrawArc(track,x,y,d,d,135,270);
            if(angle>135)g.DrawArc(active,x,y,d,d,135,angle-135);
            g.FillEllipse(face,x+4,y+4,d-8,d-8);
            float cx=x+d/2f,cy=y+d/2f;double rad=angle*Math.PI/180;
            using(var p=new Pen(Ink.Accent,3))g.DrawLine(p,cx,cy,cx+(d/2-7)*(float)Math.Cos(rad),cy+(d/2-7)*(float)Math.Sin(rad));
        }
        TextRenderer.DrawText(g,label,Font,new Point(x+d+10,y),Ink.Muted);
        using(var big=Ink.Font(12,true))TextRenderer.DrawText(g,(value>0 && unit==" st"?"+":"")+value+unit,big,new Point(x+d+10,y+20),Ink.Navy);
        if(Focused)ControlPaint.DrawFocusRectangle(g,new Rectangle(1,1,Width-3,Height-3));
    }
}
internal sealed class WaveView:Control
{
    static readonly Color Played=Color.FromArgb(246,205,122);
    static readonly Color PlayedBackground=Color.FromArgb(74,63,45);
    float[] peaks=new float[0];public double LeftEdge,RightEdge=1;
    bool movingStart,dragging;
    double? playbackPosition;
    public event Action<double,bool> Seek;
    public WaveView(){DoubleBuffered=true;Dock=DockStyle.Fill;Cursor=Cursors.SizeWE;Margin=new Padding(0);AccessibleName="Selection waveform";}
    public void SetAudio(AudioClip audio)
    {
        playbackPosition=null;
        if(audio==null){peaks=new float[0];Invalidate();return;}
        int n=Math.Min(2400,audio.Samples.Length);peaks=new float[n];float largest=1;
        for(int i=0;i<audio.Samples.Length;i++)
        {
            int bin=(int)((long)i*n/audio.Samples.Length);int amp=Math.Abs((int)audio.Samples[i]);
            if(amp>peaks[bin])peaks[bin]=amp;if(amp>largest)largest=amp;
        }
        for(int i=0;i<n;i++)peaks[i]/=largest;Invalidate();
    }
    public void ShowPlayback(double? position)
    {
        if(playbackPosition==position)return;
        playbackPosition=position;
        Invalidate();
    }
    double Fraction(int x){return Math.Max(0,Math.Min(1,(x-5.0)/Math.Max(1,Width-11)));}
    protected override void OnMouseDown(MouseEventArgs e){if(peaks.Length==0)return;double f=Fraction(e.X);movingStart=Math.Abs(f-LeftEdge)<=Math.Abs(f-RightEdge);dragging=true;Capture=true;if(Seek!=null)Seek(f,movingStart);}
    protected override void OnMouseMove(MouseEventArgs e){if(dragging && Seek!=null)Seek(Fraction(e.X),movingStart);}
    protected override void OnMouseUp(MouseEventArgs e){dragging=false;Capture=false;}
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;g.Clear(Ink.Navy);int span=Math.Max(1,Width-11),mid=Height/2;
        using(var axis=new Pen(Color.FromArgb(73,94,102)))g.DrawLine(axis,5,mid,Width-6,mid);
        if(peaks.Length==0)return;
        int a=5+(int)(span*LeftEdge),b=5+(int)(span*RightEdge);
        using(var fill=new SolidBrush(Color.FromArgb(31,67,72)))g.FillRectangle(fill,a,0,Math.Max(1,b-a),Height);
        int playhead=a;
        if(playbackPosition.HasValue && b>=a)
        {
            playhead=Math.Max(a,Math.Min(b,5+(int)(span*playbackPosition.Value)));
            using(var fill=new SolidBrush(PlayedBackground))g.FillRectangle(fill,a,0,playhead-a,Height);
        }
        using(var on=new Pen(Ink.Accent))using(var off=new Pen(Color.FromArgb(107,126,132)))using(var played=new Pen(Played))
        {
            for(int i=0;i<=span;i++)
            {
                int j=Math.Min(peaks.Length-1,(int)((long)i*peaks.Length/span));
                int lim=Math.Min(peaks.Length,(int)((long)(i+1)*peaks.Length/span));
                float peak=peaks[j];for(int k=j+1;k<lim;k++)peak=Math.Max(peak,peaks[k]);
                float h=Math.Max(0.5f,peak*(mid-6));int x=i+5;
                Pen color=x>=a&&x<=b?on:off;
                if(playbackPosition.HasValue && x>=a && x<playhead)color=played;
                g.DrawLine(color,x,mid-h,x,mid+h);
            }
            g.DrawLine(on,a,0,a,Height);g.DrawLine(on,b,0,b,Height);
        }
        using(var knob=new SolidBrush(Ink.Accent)){g.FillRectangle(knob,a-3,0,7,10);g.FillRectangle(knob,b-3,Height-10,7,10);}
        if(playbackPosition.HasValue)using(var cursor=new Pen(Played,2))g.DrawLine(cursor,playhead,0,playhead,Height);
    }
}
