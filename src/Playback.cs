using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Shizhen
{
    internal sealed class Playback : Window
    {
        readonly string source;
        readonly DispatcherTimer timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(35) };
        readonly TextBlock time=Ui.Label("",13,Ui.Ink,true),range=Ui.Label("",13,Ui.Accent,true);
        readonly TextBlock status=Ui.Label("正在读取视频…",12,Ui.Muted);
        readonly Grid selection=new Grid { Height=24,Margin=new Thickness(18,0,18,3) };
        readonly Canvas grips=new Canvas();
        readonly Thumb left,right;
        readonly StackPanel timeline=new StackPanel {Margin=new Thickness(22,10,22,0),IsEnabled=false};
        readonly ComboBox rate=new ComboBox { ItemsSource=new[]{24,30,60},Width=66 };
        readonly CheckBox sound=new CheckBox { Content="播放声音",VerticalAlignment=VerticalAlignment.Center };
        readonly Button play,save;
        internal readonly Grid Stage=new Grid { Background=Ui.Paint("#111321") };
        internal readonly Slider Seek=new Slider { Minimum=0,SmallChange=.1,LargeChange=1,IsMoveToPointEnabled=true };
        internal double Start,End;
        internal string Saved;
        internal int SavedRate;
        MediaElement player;
        CancellationTokenSource export;
        bool syncing;

        internal Playback(string path,int fps)
        {
            source=path;
            Title="拾帧 · 录屏回放与裁剪"; Width=900; Height=682; MinWidth=660; MinHeight=460;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            FontFamily=Ui.Face; Background=Ui.White;
            var root=new DockPanel {Background=Ui.White};
            var header=new DockPanel { Margin=new Thickness(22,14,22,14) };
            header.Children.Add(Ui.Row(Ui.Icon("video",Ui.Accent,23),Ui.Label("   回放与裁剪     ",18,Ui.Ink,true)));
            header.Children.Add(Ui.Label(Path.GetFileName(source),13,Ui.Muted));
            DockPanel.SetDock(header,Dock.Top); root.Children.Add(header);
            var controls=new StackPanel();
            var row=new DockPanel();
            play=Ui.Command("play","播放选段或暂停  Space",Toggle,"播放",Ui.White,Ui.Accent);
            row.Children.Add(Ui.Row(play,Ui.Command("previous","将当前位置设为起点  I",()=>Mark(true),"设起点",Ui.Ink),
                Ui.Command("next","将当前位置设为终点  O",()=>Mark(false),"设终点",Ui.Ink),
                Ui.Command("replay","恢复完整时间范围",Reset,"重置",Ui.Muted)));
            sound.Margin=new Thickness(8,0,0,0);
            sound.Click+=(s,e)=>{ if(player!=null) player.IsMuted=sound.IsChecked!=true; };
            DockPanel.SetDock(sound,Dock.Right); row.Children.Add(sound);
            time.TextAlignment=TextAlignment.Center; row.Children.Add(time);
            timeline.Children.Add(row);
            AutomationProperties.SetName(Seek,"播放位置，左右键微调");
            Seek.Margin=new Thickness(0,5,0,0);
            Seek.PreviewMouseLeftButtonDown+=(s,e)=>Pause();
            Seek.ValueChanged+=(s,e)=>{
                if(!syncing && player!=null)
                {
                    Pause();
                    player.Position=TimeSpan.FromSeconds(Seek.Value);
                }
                time.Text=Stamp(Seek.Value)+"  /  "+Stamp(Seek.Maximum);
            };
            timeline.Children.Add(Seek);
            for(int i=0;i<3;i++) selection.ColumnDefinitions.Add(new ColumnDefinition());
            var track=new Border { Background=Ui.Line,Height=11,CornerRadius=new CornerRadius(4) };
            Grid.SetColumnSpan(track,3); selection.Children.Add(track);
            var band=new Border { Background=Ui.Paint("#B9B3FF"),BorderBrush=Ui.Accent,BorderThickness=new Thickness(0,2,0,2),Height=20 };
            Grid.SetColumn(band,1); selection.Children.Add(band);
            left=Handle(true); right=Handle(false);
            Grid.SetColumnSpan(grips,3); selection.Children.Add(grips);
            grips.SizeChanged+=(s,e)=>PositionHandles();
            timeline.Children.Add(selection);
            var info=new DockPanel { Margin=new Thickness(0,6,0,0) };
            rate.SelectedItem=fps==24 || fps==60?fps:30;
            AutomationProperties.SetName(rate,"选段导出帧率");
            var speeds=Ui.Row(Ui.Label("导出帧率   ",12,Ui.Muted),rate,Ui.Label("   fps",12,Ui.Muted));
            DockPanel.SetDock(speeds,Dock.Right); info.Children.Add(speeds);
            info.Children.Add(range); timeline.Children.Add(info);
            controls.Children.Add(timeline);
            var footer=new DockPanel { Margin=new Thickness(22,7,22,16) };
            save=Ui.Command("save","另存为新 MP4，不覆盖原片  Ctrl+S",Save,"另存选段",Ui.White,Ui.Accent);
            save.IsEnabled=false;
            DockPanel.SetDock(save,Dock.Right); footer.Children.Add(save);
            status.TextWrapping=TextWrapping.Wrap; status.Margin=new Thickness(0,0,12,0);
            footer.Children.Add(status); controls.Children.Add(footer);
            DockPanel.SetDock(controls,Dock.Bottom); root.Children.Add(controls);
            root.Children.Add(Stage);
            Content=root;
            Loaded+=(s,e)=>Open();
            timer.Tick+=(s,e)=>{
                double at=player.Position.TotalSeconds;
                if(at>=End) { Pause(); Seek.Value=End; }
                else
                {
                    syncing=true;
                    Seek.Value=at;
                    syncing=false;
                }
            };
            PreviewKeyDown+=KeyPressed;
            Closing+=(s,e)=>{ if(export!=null) { e.Cancel=true; export.Cancel(); } };
            Closed+=(s,e)=>{ timer.Stop(); if(player!=null) player.Close(); };
        }

        static string Stamp(double value)
        {
            var at=TimeSpan.FromSeconds(value);
            return ((int)at.TotalMinutes).ToString("00")+":"+at.Seconds.ToString("00")+"."+(at.Milliseconds/10).ToString("00");
        }

        void Open()
        {
            player=new MediaElement { LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,
                ScrubbingEnabled=true,Stretch=Stretch.Uniform };
            Stage.Children.Add(player);
            player.MediaFailed+=(s,e)=>{
                timer.Stop(); timeline.IsEnabled=save.IsEnabled=false;
                status.Text="无法播放这段 MP4。请检查 Windows 媒体组件。录制中断时可先从首页恢复。";
            };
            player.MediaOpened+=(s,e)=>{
                if(!player.HasVideo || !player.NaturalDuration.HasTimeSpan || player.NaturalDuration.TimeSpan<=TimeSpan.Zero)
                { status.Text="没有找到可播放的视频片段。"; return; }
                Ready(player.NaturalDuration.TimeSpan.TotalSeconds,player.HasAudio);
            };
            player.MediaEnded+=(s,e)=>{ Pause(); Seek.Value=End; };
            player.Source=new Uri(source,UriKind.Absolute);
            player.Pause();
        }

        internal void Ready(double duration,bool audio)
        {
            Seek.Maximum=duration;
            sound.IsChecked=audio;
            sound.IsEnabled=audio;
            timeline.IsEnabled=true;
            time.Text=Stamp(0)+"  /  "+Stamp(duration);
            Reset();
        }

        void Reset()
        {
            Pause();
            Start=0; End=Seek.Maximum;
            Refresh();
        }

        internal void Mark(bool start)
        {
            Pause();
            if((start?End-Seek.Value:Seek.Value-Start)<.0999)
            { status.Text="起点要早于终点，请保留至少 0.1 秒。"; return; }
            if(start) Start=Seek.Value; else End=Seek.Value;
            Refresh();
        }

        Thumb Handle(bool start)
        {
            var handle=new Thumb { Width=18,Height=24,Cursor=Cursors.SizeWE,Focusable=true,
                ToolTip=start?"拖动设置起点，方向键微调":"拖动设置终点，方向键微调" };
            var template=TryFindResource("TrimHandle") as ControlTemplate;
            if(template!=null) handle.Template=template;
            AutomationProperties.SetName(handle,(string)handle.ToolTip);
            handle.DragStarted+=(s,e)=>{ Pause(); handle.Focus(); };
            handle.DragDelta+=(s,e)=>{
                if(grips.ActualWidth>0) MoveHandle(start,e.HorizontalChange*Seek.Maximum/grips.ActualWidth);
            };
            grips.Children.Add(handle);
            return handle;
        }

        internal void MoveHandle(bool start,double seconds)
        {
            if(Seek.Maximum<.1) return;
            Seek.Value=start?Layout.Clamp(Start+seconds,0,End-.1):Layout.Clamp(End+seconds,Start+.1,Seek.Maximum);
            Mark(start);
        }

        void PositionHandles()
        {
            double span=grips.ActualWidth/Seek.Maximum;
            Canvas.SetLeft(left,Start*span-left.Width);
            Canvas.SetLeft(right,End*span);
        }

        void Refresh()
        {
            selection.ColumnDefinitions[0].Width=new GridLength(Start,GridUnitType.Star);
            selection.ColumnDefinitions[1].Width=new GridLength(End-Start,GridUnitType.Star);
            selection.ColumnDefinitions[2].Width=new GridLength(Seek.Maximum-End,GridUnitType.Star);
            PositionHandles();
            range.Text="选段    "+Stamp(Start)+"    至    "+Stamp(End)+"     ·     共 "+Stamp(End-Start);
            save.IsEnabled=End-Start>=.0999;
            status.Text=save.IsEnabled?"拖动两端裁剪，或按 I 设起点、O 设终点。另存会保留原片。":"视频太短，暂不支持裁剪。";
        }

        void Pause()
        {
            if(!timer.IsEnabled) return;
            timer.Stop(); player.Pause();
            play.Content=Ui.Row(Ui.Icon("play",Ui.White),Ui.Label("  播放",13,Ui.White,true));
        }

        void Toggle()
        {
            if(player==null || !timeline.IsEnabled) return;
            if(timer.IsEnabled) { Pause(); return; }
            if(Seek.Value<Start || Seek.Value>=End) Seek.Value=Start;
            player.Position=TimeSpan.FromSeconds(Seek.Value);
            player.Play(); timer.Start();
            play.Content=Ui.Row(Ui.Icon("pause",Ui.White),Ui.Label("  暂停",13,Ui.White,true));
        }

        void KeyPressed(object sender,KeyEventArgs e)
        {
            if(rate.IsDropDownOpen) return;
            if(e.Key==Key.Escape) Close();
            else if(!timeline.IsEnabled) return;
            else if(e.Key==Key.Space && !(e.OriginalSource is CheckBox)) Toggle();
            else if(e.Key==Key.I || e.Key==Key.O) Mark(e.Key==Key.I);
            else if(e.Key==Key.S && Keyboard.Modifiers==ModifierKeys.Control && save.IsEnabled && !e.IsRepeat) Save();
            else if(e.Key==Key.Left || e.Key==Key.Right)
            {
                double step=(e.Key==Key.Left?-1:1)*(Keyboard.Modifiers==ModifierKeys.Shift?1:.1);
                if(e.OriginalSource==left || e.OriginalSource==right) MoveHandle(e.OriginalSource==left,step);
                else Seek.Value=Layout.Clamp(Seek.Value+step,0,Seek.Maximum);
            }
            else return;
            e.Handled=true;
        }

        async void Save()
        {
            if(export!=null) { export.Cancel(); return; }
            Pause();
            var dialog=new Microsoft.Win32.SaveFileDialog { Title="另存选段",Filter="MP4 视频|*.mp4",AddExtension=true,
                InitialDirectory=Path.GetDirectoryName(source),FileName=Path.GetFileNameWithoutExtension(source)+"-选段.mp4",
                OverwritePrompt=false };
            if(dialog.ShowDialog(this)!=true) return;
            var job=export=new CancellationTokenSource();
            var title=save.Content;
            timeline.IsEnabled=false;
            save.Content=Ui.Label("取消导出",13,Ui.White,true);
            status.Text="正在生成选段…";
            try
            {
                int fps=(int)rate.SelectedItem;
                string path=dialog.FileName;
                await Task.Run(()=>Movie.Trim(source,path,Start,End,fps,job.Token,seconds=>
                    Dispatcher.BeginInvoke(new Action(()=>{
                        if(job==export) status.Text="正在生成选段   "+Math.Min(.99,seconds/(End-Start)).ToString("P0");
                    }))));
                Saved=path;
                SavedRate=fps;
                status.Text="已另存 "+Path.GetFileName(path)+"。原片仍保留。";
            }
            catch(OperationCanceledException) { status.Text="已取消导出，原片仍保留。"; }
            catch(Exception ex) { status.Text="导出失败，原片仍保留。"; Local.Error(this,ex); }
            finally
            {
                timeline.IsEnabled=true; save.Content=title;
                export=null; job.Dispose();
            }
        }
    }
}
