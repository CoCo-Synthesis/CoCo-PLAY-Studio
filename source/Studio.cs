using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Forms;

internal sealed class Studio:Form
{
    readonly WaveView wave=new WaveView();
    readonly NumericUpDown start=TimeBox(),end=TimeBox();
    readonly Dial shift=new Dial("Transpose"," st",-24,24,0),speed=new Dial("Tempo","%",25,200,100),gain=new Dial("Volume","%",0,200,100);
    readonly Button browse=Button("Open file…",true),convert=Button("Convert selection",true),listen=Button("Hear source"),play=Button("Preview PLAY",true),copy=Button("Copy BASIC"),save=Button("Save .BAS…"),stop=Button("Stop");
    readonly Label filename=Label("Open a WAV, MP3, or PLAY listing",12,true),status=Label("Ready",9,false),summary=Label("",9,false);
    readonly TextBox output=new TextBox();
    readonly TrackBar sourceVolume=new TrackBar{Maximum=100,Value=100,TickStyle=TickStyle.None,AutoSize=false,Size=new Size(88,24),Anchor=AnchorStyles.Left,AccessibleName="Source playback volume"};
    readonly Label sourceLevel=Label("Source 100%",9,true);
    readonly CheckBox fast=new CheckBox{Text="High-speed POKE off (1×)",AutoSize=true,Anchor=AnchorStyles.Left};
    readonly CheckBox legacy=new CheckBox{Text="Use T255 L255 as the initial timing for this listing",AutoSize=true,Anchor=AnchorStyles.Left,Visible=false};
    FlowLayoutPanel times;
    string importedText;
    readonly Timer timer=new Timer{Interval=33};
    readonly ToolTip tips=new ToolTip();
    AudioClip audio; List<Tone> baseline; string sourcePath="";
    List<PitchFrame> detectedPitches;
    int outsideRange;
    AudioPlayback playback;
    bool busy,sync,playing,playingSource;
    TableLayoutPanel layout;
    static NumericUpDown TimeBox(){return new NumericUpDown{DecimalPlaces=3,Increment=0.01m,Maximum=10000000,Width=92,Anchor=AnchorStyles.Left,TextAlign=HorizontalAlignment.Right};}
    static Label Label(string s,int size,bool bold)
    {return new Label{Text=s,Font=Ink.Font(size,bold),ForeColor=bold?Ink.Navy:Ink.Muted,AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(0,0,8,0)};}
    static Button Button(string s,bool primary=false)
    {
        var b=new Button{Text=s,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,FlatStyle=FlatStyle.Flat,BackColor=primary?Ink.Teal:Color.White,
            ForeColor=primary?Color.White:Ink.Navy,Font=Ink.Font(9,true),Padding=new Padding(8,3,8,3),Cursor=Cursors.Hand,Anchor=AnchorStyles.Left,Margin=new Padding(0,0,8,0)};
        b.FlatAppearance.BorderColor=primary?Ink.Teal:Color.FromArgb(193,208,208);return b;
    }
    static FlowLayoutPanel Row(){return new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.LeftToRight,WrapContents=false,Margin=new Padding(0),Padding=new Padding(0,4,0,0)};}
    public Studio()
    {
        Text="CoCo PLAY Studio";Font=Ink.Font(10);BackColor=Ink.Paper;
        ClientSize=new Size(880,695);MinimumSize=new Size(810,680);StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.Dpi;
        layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=12,Padding=new Padding(22,12,22,10),Margin=Padding.Empty};
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach(int h in new[]{43,42,72,46,32,70,37,-1,45,27})
            layout.RowStyles.Add(h<0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));
        layout.RowCount=10;Controls.Add(layout);
        layout.Controls.Add(Label("CoCo PLAY Studio",21,true),0,0);
        var file=Row();file.Controls.Add(browse);file.Controls.Add(filename);filename.AutoEllipsis=true;filename.AutoSize=false;filename.Width=570;filename.Height=28;layout.Controls.Add(file,0,1);
        layout.Controls.Add(wave,0,2);
        times=Row();times.Controls.Add(Label("Start (s)",9,true));times.Controls.Add(start);times.Controls.Add(Label("End (s)",9,true));times.Controls.Add(end);times.Controls.Add(listen);times.Controls.Add(convert);times.Controls.Add(legacy);layout.Controls.Add(times,0,3);
        times.Controls.Add(sourceLevel);times.Controls.Add(sourceVolume);
        times.Controls.SetChildIndex(sourceLevel,times.Controls.IndexOf(convert));
        times.Controls.SetChildIndex(sourceVolume,times.Controls.IndexOf(convert));
        tips.SetToolTip(sourceVolume,"Listening volume for Hear source. 0% mutes playback.");
        sourceVolume.ValueChanged+=delegate{
            sourceLevel.Text="Source "+sourceVolume.Value+"%";
            if(playing && playingSource)
                try{playback.SetListeningVolume(sourceVolume.Value);}catch(Exception ex){Stop();Error(ex);}
        };
        legacy.CheckedChanged+=delegate{
            if(sync || importedText==null)return;
            SetBaseline(BasicScore.Parse(importedText,legacy.Checked));UpdateOutput();
        };
        tips.SetToolTip(legacy,"For older ConvertWav2Play output that relies on the calling program to set fast timing. Explicit T and L commands take effect as usual.");
        layout.Controls.Add(Label("Adjust output",12,true),0,4);
        var rack=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty};
        foreach(var dial in new[]{shift,speed,gain})
        {
            rack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,33.333f));rack.Controls.Add(dial);
            tips.SetToolTip(dial,"Drag up or right to increase. Use the wheel or arrow keys for fine steps. Double-click to reset.");
            dial.Changed+=delegate{if(!sync)UpdateOutput();};
        }
        layout.Controls.Add(rack,0,5);
        var heading=Row();heading.Controls.Add(Label("PLAY listing",12,true));heading.Controls.Add(summary);layout.Controls.Add(heading,0,6);
        output.Multiline=true;output.ReadOnly=true;output.WordWrap=false;output.ScrollBars=ScrollBars.Both;output.Dock=DockStyle.Fill;
        output.Font=new Font("Consolas",10.5f);output.BackColor=Ink.Navy;output.ForeColor=Color.FromArgb(197,247,222);output.BorderStyle=BorderStyle.FixedSingle;output.MaxLength=0;output.Margin=Padding.Empty;
        layout.Controls.Add(output,0,7);
        var actions=Row();foreach(var b in new[]{play,stop,copy,save})actions.Controls.Add(b);actions.Controls.Add(fast);layout.Controls.Add(actions,0,8);layout.Controls.Add(status,0,9);
        tips.SetToolTip(wave,"Drag either end of the highlighted range. Use the time boxes for millisecond precision.");
        tips.SetToolTip(fast,"Choose the CoCo 3 clock for conversion and preview. Off = POKE 65496,0. On = POKE 65497,0. With an imported listing, this changes the preview clock.");
        browse.Click+=async delegate{using(var d=new OpenFileDialog{Filter="Audio and BASIC files|*.wav;*.mp3;*.bas|Audio files|*.wav;*.mp3|PLAY listings|*.bas",Title="Open audio or an existing PLAY listing"})if(d.ShowDialog(this)==DialogResult.OK)await LoadPath(d.FileName);};
        convert.Click+=async delegate{await ConvertRange();};play.Click+=async delegate{await Audition(false);};listen.Click+=async delegate{await Audition(true);};
        stop.Click+=delegate{Stop();status.Text="Playback stopped.";};
        fast.CheckedChanged+=async delegate{
            fast.Text=fast.Checked?"High-speed POKE on (2×)":"High-speed POKE off (1×)";
            bool restartPreview=playing && !playingSource;
            if(detectedPitches!=null)
            {
                RemapPitch();
                UpdateOutput(stopPlayback:!playing || !playingSource);
            }
            if(restartPreview)await Audition(false);
        };
        copy.Click+=delegate{try{Clipboard.SetText(output.Text);status.Text="Copied the PLAY listing.";}catch(Exception ex){Error(ex);}};
        save.Click+=delegate{using(var d=new SaveFileDialog{Filter="BASIC listing|*.bas",DefaultExt="bas",AddExtension=true,FileName=Path.GetFileNameWithoutExtension(sourcePath)+"_PLAY.bas"})
            if(d.ShowDialog(this)==DialogResult.OK)try{File.WriteAllText(d.FileName,output.Text,Encoding.ASCII);status.Text="Saved "+Path.GetFileName(d.FileName);}catch(Exception ex){Error(ex);}};
        start.ValueChanged+=delegate{RangeChanged();};end.ValueChanged+=delegate{RangeChanged();};
        wave.Seek+=(fraction,isStart)=>{if(busy||audio==null)return;var box=isStart?start:end;decimal desired=Math.Round((decimal)(fraction*audio.Seconds),3);
            box.Value=Math.Max(0,Math.Min(box.Maximum,isStart?Math.Min(desired,end.Value):Math.Max(desired,start.Value)));};
        timer.Tick+=delegate{UpdatePlayback();};
        FormClosed+=delegate{Stop();tips.Dispose();timer.Dispose();};
        EnableControls();
    }
    void EnableControls()
    {
        bool hasAudio=audio!=null && !busy,hasScore=baseline!=null&&!busy;
        browse.Enabled=!busy;start.Enabled=end.Enabled=wave.Enabled=hasAudio;
        listen.Enabled=hasAudio && EndSample()>StartSample();
        sourceVolume.Enabled=sourceLevel.Enabled=hasAudio;
        convert.Enabled=listen.Enabled && EndSample()-StartSample()>=audio.Rate/60;
        play.Enabled=copy.Enabled=save.Enabled=hasScore && output.TextLength>0;
        shift.Enabled=hasScore && shift.CanAdjust;speed.Enabled=gain.Enabled=hasScore;
        fast.Enabled=hasAudio || hasScore;legacy.Enabled=hasScore;stop.Enabled=playing;
        UseWaitCursor=busy;
    }
    int StartSample(){return audio==null?0:(int)Math.Min(audio.Samples.Length,Math.Round((double)start.Value*audio.Rate));}
    int EndSample(){return audio==null?0:Math.Min(audio.Samples.Length,(int)Math.Min(int.MaxValue,Math.Round((double)end.Value*audio.Rate)));}
    void RangeChanged()
    {
        if(sync||audio==null)return;Stop();baseline=null;detectedPitches=null;outsideRange=0;output.Clear();summary.Text="";
        wave.LeftEdge=StartSample()/(double)audio.Samples.Length;wave.RightEdge=EndSample()/(double)audio.Samples.Length;wave.Invalidate();
        status.Text=end.Value<=start.Value?"End must be later than start.":"Range changed. Convert the selection to update the listing.";
        EnableControls();
    }
    void Error(Exception ex){status.Text=ex.Message;MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Information);}
    void UpdatePlayback()
    {
        if(!playing)return;
        try
        {
            if(!playback.Playing)
            {
                Stop();status.Text="Playback complete.";
                return;
            }
            if(playingSource)
            {
                double sample=StartSample()+playback.PositionSamples();
                wave.ShowPlayback(Math.Min(sample,EndSample())/audio.Samples.Length);
            }
        }
        catch(Exception ex){Stop();Error(ex);}
    }
    void Stop()
    {
        timer.Stop();playing=false;
        if(playback!=null){playback.Dispose();playback=null;}
        wave.ShowPlayback(null);
        stop.Enabled=false;
    }
    internal async Task LoadPath(string path)
    {
        Stop();busy=true;EnableControls();status.Text="Opening "+Path.GetFileName(path)+"…";
        try
        {
            bool bas=Path.GetExtension(path).Equals(".bas",StringComparison.OrdinalIgnoreCase);
            AudioClip newAudio=null;List<Tone> imported=null;string listing=null;
            if(bas)imported=await Task.Run(()=>{listing=File.ReadAllText(path);return BasicScore.Parse(listing);});
            else newAudio=await Task.Run(()=>AudioReader.Load(path));
            if(IsDisposed)return;
            sync=true;audio=newAudio;detectedPitches=null;outsideRange=0;SetBaseline(imported);importedText=listing;sourcePath=path;filename.Text=Path.GetFileName(path);tips.SetToolTip(filename,path);
            legacy.Checked=false;
            foreach(Control control in times.Controls)control.Visible=control==legacy?bas:!bas;
            decimal duration=audio==null?0:Math.Ceiling((decimal)audio.Seconds*1000)/1000;
            start.Value=end.Value=0;start.Maximum=end.Maximum=duration;end.Value=duration;
            shift.Value=0;speed.Value=gain.Value=100;wave.LeftEdge=0;wave.RightEdge=1;wave.SetAudio(audio);
            output.Clear();summary.Text="";sync=false;
            if(bas){UpdateOutput();status.Text="Opened existing PLAY statements.";}
            else status.Text=String.Format("{0:N0} Hz  ·  {1:0.000} s   |   Drag the range handles or enter times, then convert.",audio.Rate,audio.Seconds);
        }catch(Exception ex){if(!IsDisposed)Error(ex);}finally{sync=false;busy=false;if(!IsDisposed)EnableControls();}
    }
    internal async Task ConvertRange()
    {
        Stop();busy=true;EnableControls();status.Text="Analyzing selected audio…";
        try{int a=StartSample(),b=EndSample();var clip=audio;var pitches=await Task.Run(()=>Converter.Analyze(clip,a,b));
            if(!IsDisposed){detectedPitches=pitches;RemapPitch();UpdateOutput();}}
        catch(Exception ex){if(!IsDisposed)Error(ex);}finally{busy=false;if(!IsDisposed)EnableControls();}
    }
    void RemapPitch()
    {
        var notes=Converter.Quantize(detectedPitches,fast.Checked,out outsideRange);
        sync=true;
        try{SetBaseline(notes);}
        finally{sync=false;}
    }
    void SetBaseline(List<Tone> notes)
    {
        baseline=notes;
        int low,high;
        if(notes==null || !BasicScore.PitchRange(notes,out low,out high)){shift.SetLimits(0,0);return;}
        shift.SetLimits(Math.Max(-24,-low),Math.Min(24,59-high));
    }
    void UpdateOutput(bool stopPlayback=true)
    {
        if(baseline==null)return;
        if(stopPlayback)Stop();
        try{
            int clipped;var notes=BasicScore.Adjust(baseline,shift.Value,speed.Value,gain.Value,out clipped);
            output.Text=BasicScore.Format(notes);double seconds=notes.Sum(t=>(long)t.Ticks)/60.0;
            summary.Text=String.Format("{0:N0} events   ·   {1:0.00} s",notes.Count,seconds);
            int low,high;
            if(BasicScore.PitchRange(notes,out low,out high)){
                summary.Text+="   ·   "+BasicScore.PitchName(low);
                if(low!=high)summary.Text+=" to "+BasicScore.PitchName(high);
            }else summary.Text+="   ·   rests only";
            if(outsideRange>0)
                status.Text=String.Format("{0:N0} source ticks outside the target clock's pitch range use the closest playable note.",outsideRange);
            else if(clipped>0)
                status.Text=String.Format("{0:N0} events reached the O1-O5 pitch limit.",clipped);
            else if(!playing)
                status.Text="Ready to preview, copy, or save.";
        }catch(InvalidDataException ex){output.Clear();summary.Text="";status.Text=ex.Message;}
        EnableControls();
    }
    async Task Audition(bool original)
    {
        Stop();busy=true;EnableControls();status.Text="Preparing preview…";
        try
        {
            int a=StartSample(),b=EndSample();var clip=audio;string basic=output.Text;bool doubleSpeed=fast.Checked;
            if(!original)
            {
                clip=await Task.Run(()=>Preview.Render(BasicScore.Parse(basic),doubleSpeed));
                a=0;b=clip.Samples.Length;
            }
            if(IsDisposed)return;
            playback=new AudioPlayback(clip,a,b,original?sourceVolume.Value:100);playing=true;playingSource=original;
            if(original)wave.ShowPlayback(a/(double)clip.Samples.Length);
            timer.Start();
            status.Text=original?"Playing selected source audio.":"Playing synthesized PLAY output.";
        }catch(Exception ex){Stop();if(!IsDisposed)Error(ex);}
        finally{busy=false;if(!IsDisposed)EnableControls();}
    }
}
internal static class Program
{
    [STAThread] static void Main(string[] args)
    {
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        var form=new Studio();
        if(args.Length==1)form.Shown+=async delegate{await form.LoadPath(args[0]);};
        Application.Run(form);
    }
}
