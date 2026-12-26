using System;
using System.IO;
using System.Linq;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FilePath=System.IO.Path;

namespace Shizhen
{
    // Only the UI thread changes channel controls. The mixer reads them on its worker.
    internal sealed class Recording
    {
        public string Path;
        public string PlaybackId,MicrophoneId;
        public int Rate=24;
        public bool Pointer=true, PenKey, Halo,Hardware,HardwareFallback;
        public Sound Sources;
        volatile int speaker=100, microphone=100;
        volatile int speakerBreaks, microphoneBreaks;
        volatile Sound muted;
        public Sound Active { get { return Sources & ~muted; } }
        public Sound Audible
        {
            get { return Active & ((speaker>0?Sound.System:0) | (microphone>0?Sound.Microphone:0)); }
        }
        public readonly Mark[] InitialMarks=new Mark[0];
        public readonly Rect[] Masks=new Rect[0];
        readonly Size extent;

        public Recording(Page page=null)
        {
            if(page==null || page.Items.Count==0) return;
            extent=page.Frame.Size;
            if(page.Items.Any(m=>!page.Frame.Contains(m.Bounds)))
                throw new ArgumentException("请先把标注和遮挡全部移入录屏选区。");
            // Never carry the still image or a mosaic's cached source into the recording.
            Masks=page.Covers().ToArray();
            var offset=new Vector(-page.Frame.X,-page.Frame.Y);
            InitialMarks=page.Items.Where(m=>m.Tool!=Tool.Mosaic && m.Tool!=Tool.Cover)
                .Select(m=>m.Shift(offset)).ToArray();
            if(Masks.Length+InitialMarks.Length!=page.Items.Count)
                throw new ArgumentException("遮挡区域过小，请扩大后再开始录制。");
        }

        public void CheckExtent(Size size)
        {
            if((Masks.Length!=0 || InitialMarks.Length!=0) && size!=extent)
                throw new ArgumentException("录屏范围与标注不一致，请重新选择。");
        }

        // Fixed redactions are independent of the editable ink. Mask the pixels last,
        // including cursor and live pen, before the first and every subsequent write.
        public void Blackout(byte[] pixels)
        {
            if(Masks.Length==0) return;
            int stride=checked((int)extent.Width*4);
            if(pixels.Length!=checked(stride*(int)extent.Height)) throw new ArgumentException("录屏像素与遮挡范围不一致。");
            foreach(var box in Masks)
            {
                int left=(int)box.Left, width=(int)Math.Ceiling(box.Right)-left;
                for(int y=(int)box.Top;y<box.Bottom;y++)
                    Array.Clear(pixels,y*stride+4*left,4*width);
            }
        }

        // Remember even a mute/unmute pair that fits inside a single blocked frame write.
        public int Breaks(Sound source) { return source==Sound.System?speakerBreaks:microphoneBreaks; }

        void Interrupt(Sound source)
        {
            if(source==Sound.System) speakerBreaks++;
            else microphoneBreaks++;
        }

        public void ToggleMute(Sound source)
        {
            muted^=source;
            if((muted&source)!=0) Interrupt(source);
        }

        public int Gain(Sound source) { return source==Sound.System?speaker:microphone; }
        public void SetGain(Sound source,int value)
        {
            if(value<0 || value>150) throw new ArgumentOutOfRangeException("value");
            if(source==Sound.System) speaker=value;
            else if(source==Sound.Microphone) microphone=value;
            else throw new ArgumentOutOfRangeException("source");
            if(value==0) Interrupt(source);
        }
    }

    internal sealed class RecordDialog : Window
    {
        internal readonly RadioButton mp4=Format("MP4 视频"),gif=Format("GIF 动图");
        internal readonly CheckBox speaker,mic,cursor,penKey,halo,hardware;
        internal readonly Recording Settings;
        internal readonly ComboBox rate=new ComboBox(),playbackList=new ComboBox(),inputList=new ComboBox();
        internal readonly Button test,replay;
        readonly StackPanel panel=new StackPanel { Margin=new Thickness(24,20,24,22),Background=Ui.White };
        readonly DockPanel trialRow=new DockPanel { Margin=new Thickness(0,8,0,0) };
        readonly TextBlock meter=Ui.Label("试音只保留在内存中",12,Ui.Muted);
        CancellationTokenSource trial;
        byte[] sample;
        bool closed,checking;
        readonly EncoderInfo codecs;
        readonly FrameworkElement speakerLevel,micLevel;
        readonly StackPanel speed;
        readonly TextBlock load=Ui.Label("",12,Ui.Muted);
        readonly long pixels;
        readonly Size extent;
        public int Rate { get { return gif.IsChecked==true?12:(int)rate.SelectedItem; } }
        readonly TextBlock file=Ui.Label("",13,Ui.Ink,true),folder=Ui.Label("",12,Ui.Muted);
        readonly TextBlock hint=Ui.Label("",12,Ui.Muted);
        readonly bool output,input;
        public string Destination { get; private set; }
        public bool Pointer { get { return cursor.IsChecked==true; } }
        public Sound Sources
        {
            get
            {
                if(gif.IsChecked==true) return Sound.None;
                return (speaker.IsChecked==true && output?Sound.System:Sound.None) |
                    (mic.IsChecked==true && input?Sound.Microphone:Sound.None);
            }
        }

        public RecordDialog(Rect area,AudioDevice[] playback,AudioDevice[] microphone,EncoderInfo encoders,Recording options=null)
        {
            Settings=options??new Recording();
            extent=area.Size;
            Settings.CheckExtent(area.Size);
            codecs=encoders;
            output=playback.Length>0 && codecs.Audio;
            input=microphone.Length>0 && codecs.Audio;
            Title="拾帧 · 录制设置"; FontFamily=Ui.Face; Background=Ui.White;
            WindowStartupLocation=WindowStartupLocation.CenterScreen; ResizeMode=ResizeMode.NoResize;
            SizeToContent=SizeToContent.Height; Width=540; MaxHeight=SystemParameters.WorkArea.Height;
            Content=new ScrollViewer {Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            var header=new DockPanel();
            var dimensions=Ui.Label(area.Width+" × "+area.Height+" px",13,Ui.Muted,true);
            DockPanel.SetDock(dimensions,Dock.Right); header.Children.Add(dimensions);
            header.Children.Add(Ui.Row(Ui.Icon("video",Ui.Accent,23),Ui.Label("   屏幕录制",20,Ui.Ink,true)));
            panel.Children.Add(header);
            pixels=(long)area.Width*(long)area.Height;
            rate.ItemsSource=new[]{24,30,60};
            rate.SelectedItem=pixels>=6000000?24:30;
            rate.Width=68; rate.Padding=new Thickness(8,4,6,4); rate.FontSize=14;
            AutomationProperties.SetName(rate,"MP4 目标帧率");
            var formats=new DockPanel {Margin=new Thickness(0,21,0,7)};
            speed=Ui.Row(Ui.Label("目标帧率    ",13,Ui.Muted),rate,Ui.Label("   fps",13,Ui.Ink));
            DockPanel.SetDock(speed,Dock.Right); formats.Children.Add(speed); formats.Children.Add(Ui.Row(mp4,gif));
            panel.Children.Add(formats);
            var quality=new DockPanel { Margin=new Thickness(0,1,0,12) };
            hardware=new CheckBox { Content="优先显卡编码",FontSize=12,Foreground=Ui.Ink,VerticalAlignment=VerticalAlignment.Center,
                Margin=new Thickness(8,4,0,4),ToolTip="先用空白画面测试 NVIDIA NVENC，不可用时自动尝试软件编码。",
                IsChecked=codecs.Nvenc && (!codecs.Software || pixels>=6000000),IsEnabled=codecs.Software };
            DockPanel.SetDock(hardware,Dock.Right);
            quality.Children.Add(hardware);
            load.TextWrapping=TextWrapping.Wrap;
            quality.Children.Add(load);
            panel.Children.Add(quality);
            mp4.IsEnabled=codecs.Mp4; gif.IsEnabled=codecs.Gif;
            if(!codecs.Mp4) mp4.ToolTip="FFmpeg 缺少 libx264 或 MP4 封装支持";
            if(!codecs.Gif) gif.ToolTip="FFmpeg 缺少 GIF 编码器";
            speaker=Source("speaker","系统声音",output && playback[0].Default);
            mic=Source("mic","麦克风",false);
            speakerLevel=Volume(Settings,Sound.System,false); micLevel=Volume(Settings,Sound.Microphone,false);
            var audio=new StackPanel();
            audio.Children.Add(SourceRow(speaker,playbackList,playback,speakerLevel,"播放设备"));
            audio.Children.Add(new Border {Background=Ui.Line,Height=1,Margin=new Thickness(4,0,4,0)});
            audio.Children.Add(SourceRow(mic,inputList,microphone,micLevel,"输入设备"));
            var box=Ui.Box(Ui.Paper,12,audio); box.Padding=new Thickness(11,2,11,2);
            panel.Children.Add(box);
            test=Ui.Command("mic","按当前选项试录 3 秒声音",()=>TryAudio(false),"试音 3 秒",Ui.Accent,Ui.Soft);
            replay=Ui.Command("play","回放刚才的试音",()=>TryAudio(true),"回放",Ui.Accent,Ui.Soft);
            var listen=Ui.Row(test,replay); DockPanel.SetDock(listen,Dock.Left);
            meter.Margin=new Thickness(11,0,0,0);
            trialRow.Children.Add(listen); trialRow.Children.Add(meter);
            panel.Children.Add(trialRow);
            hint.Margin=new Thickness(1,9,0,0); hint.TextWrapping=TextWrapping.Wrap;
            panel.Children.Add(hint);
            cursor=new CheckBox {Content="录入鼠标指针",IsChecked=true,FontSize=13,Foreground=Ui.Ink,
                Margin=new Thickness(0,15,0,16),VerticalContentAlignment=VerticalAlignment.Center};
            halo=new CheckBox {Content="指针光圈",IsChecked=false,FontSize=13,Foreground=Ui.Ink,
                Margin=new Thickness(22,15,0,16),VerticalContentAlignment=VerticalAlignment.Center,
                ToolTip="在录制画面里用暖色圆环标出鼠标位置"};
            cursor.Checked+=(s,e)=>halo.IsEnabled=true;
            cursor.Unchecked+=(s,e)=>halo.IsEnabled=false;
            penKey=new CheckBox {Content="全局切换画笔   Ctrl + Shift + F6",IsChecked=false,FontSize=13,
                Foreground=Ui.Ink,Margin=new Thickness(22,15,0,16),VerticalContentAlignment=VerticalAlignment.Center,
                ToolTip="仅本次录制期间生效。按一次画图，再按一次操作下方应用。"};
            panel.Children.Add(Ui.Row(cursor,halo,penKey));
            if(Settings.Masks.Length>0 || Settings.InitialMarks.Length>0)
            {
                bool locked=Settings.Masks.Length>0;
                string text=locked?Settings.Masks.Length+" 处区域将全程固定为黑块，不随窗口移动。其他标注可编辑。":
                    "开场带入 "+Settings.InitialMarks.Length+" 个标注，录制时可以移动、擦除或清空。";
                var notice=Ui.Label(text,12,Ui.Ink);
                notice.TextWrapping=TextWrapping.Wrap; notice.Margin=new Thickness(8,0,0,0);
                var line=new DockPanel();
                line.Children.Add(Ui.Icon(locked?"lock":"pen",Ui.Accent,18)); line.Children.Add(notice);
                var callout=Ui.Box(Ui.Soft,8,line,10);
                callout.Margin=new Thickness(0,0,0,14); panel.Children.Add(callout);
            }
            var location=new DockPanel();
            var browse=Ui.Command("folder","自选文件名和保存位置",Browse,"更改",Ui.Accent,Ui.Soft);
            DockPanel.SetDock(browse,Dock.Right); location.Children.Add(browse);
            var name=new StackPanel { Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center };
            name.Children.Add(file); name.Children.Add(folder); location.Children.Add(name); panel.Children.Add(location);
            var bottom=new DockPanel { Margin=new Thickness(0,21,0,0) };
            var actions=Ui.Row(Ui.Command("close","返回选区",Close,"返回",Ui.Muted),
                Ui.Command("play","倒计时两秒后开始录制",()=>Start(),"开始录制",Ui.White,Ui.Accent));
            DockPanel.SetDock(actions,Dock.Right); bottom.Children.Add(actions);
            bottom.Children.Add(Ui.Label("倒计时 2 秒  ·  返回选区按 M 可预设遮挡",12,Ui.Muted));
            panel.Children.Add(bottom);
            string dir=Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (String.IsNullOrEmpty(dir)) dir=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            Destination=FilePath.Combine(dir,"拾帧录制 "+DateTime.Now.ToString("yyyy-MM-dd HHmmss")+".mp4");
            mp4.Checked+=Refresh; gif.Checked+=Refresh;
            rate.SelectionChanged+=Refresh;
            speaker.Checked+=Refresh; speaker.Unchecked+=Refresh;
            mic.Checked+=Refresh; mic.Unchecked+=Refresh;
            playbackList.SelectionChanged+=Refresh; inputList.SelectionChanged+=Refresh;
            audio.AddHandler(Slider.ValueChangedEvent,new RoutedPropertyChangedEventHandler<double>((s,e)=>ResetTrial()));
            if(codecs.Mp4) mp4.IsChecked=true; else gif.IsChecked=true;
            PreviewKeyDown+=(s,e)=>{
                if(e.Key!=Key.Escape || rate.IsDropDownOpen || playbackList.IsDropDownOpen || inputList.IsDropDownOpen) return;
                if(trial!=null) trial.Cancel(); else Close();
                e.Handled=true;
            };
            Closed+=(s,e)=>{
                closed=true;
                if(trial!=null) trial.Cancel();
                else ClearSample();
            };
        }

        static RadioButton Format(string caption)
        {
            return new RadioButton { Content=caption,FontSize=14,Foreground=Ui.Ink,Padding=new Thickness(6,0,0,0),
                Margin=new Thickness(0,0,8,0),VerticalContentAlignment=VerticalAlignment.Center };
        }

        static CheckBox Source(string icon,string title,bool on)
        {
            var option=new CheckBox { Content=Ui.Row(Ui.Icon(icon,Ui.Accent,18),Ui.Label("  "+title,13,Ui.Ink,true)),
                Padding=new Thickness(8,9,0,9),Margin=new Thickness(4,0,0,0),Width=113,
                VerticalContentAlignment=VerticalAlignment.Center,IsChecked=on,Cursor=Cursors.Hand };
            AutomationProperties.SetName(option,"录入"+title);
            return option;
        }

        static DockPanel SourceRow(CheckBox source,ComboBox list,AudioDevice[] devices,FrameworkElement volume,string name)
        {
            var row=new DockPanel { Margin=new Thickness(0,7,0,7) };
            DockPanel.SetDock(volume,Dock.Right);
            row.Children.Add(volume); row.Children.Add(source);
            if(devices.Length==0) row.Children.Add(Ui.Label("未找到"+name,12,Ui.Muted));
            else
            {
                list.ItemsSource=devices; list.SelectedIndex=0;
                list.Margin=new Thickness(0,0,9,0); list.FontSize=12;
                list.VerticalAlignment=VerticalAlignment.Center;
                list.MaxDropDownHeight=200;
                AutomationProperties.SetName(list,"选择"+name);
                row.Children.Add(list);
            }
            return row;
        }

        internal static FrameworkElement Volume(Recording settings,Sound source,bool dark)
        {
            var amount=Ui.Label(settings.Gain(source)+"%",13,dark?Ui.White:Ui.Accent,true);
            var slider=new Slider { Minimum=0,Maximum=150,Value=settings.Gain(source),Width=114,LargeChange=10,
                SmallChange=1,IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center };
            if(dark) { slider.Height=32; slider.Foreground=Ui.Paint("#A6A0FF"); slider.Background=Ui.Paint("#565E7A"); }
            string title=AudioInput.Label(source)+"录制音量";
            AutomationProperties.SetName(slider,title+"，0 到 150%");
            slider.ToolTip=title+"，只影响本次录制";
            slider.ValueChanged+=(s,e)=>{
                int value=(int)Math.Round(slider.Value);
                settings.SetGain(source,value);
                amount.Text=value+"%";
            };
            var reset=Ui.Button(title+"，恢复到 100%",amount,()=>slider.Value=100);
            reset.Width=48; reset.Height=30;
            return Ui.Row(slider,reset);
        }

        void ClearSample()
        {
            if(sample!=null) Array.Clear(sample,0,sample.Length);
            sample=null;
        }

        void ResetTrial()
        {
            ClearSample();
            replay.IsEnabled=false;
            test.IsEnabled=Settings.Audible!=Sound.None;
            meter.Text=test.IsEnabled?"试音只保留在内存中":"请先选择音源并调高音量";
        }

        void SelectAudio()
        {
            Settings.Sources=Sources;
            var player=playbackList.SelectedItem as AudioDevice;
            var recorder=inputList.SelectedItem as AudioDevice;
            Settings.PlaybackId=player==null?null:player.Id;
            Settings.MicrophoneId=recorder==null?null:recorder.Id;
            playbackList.ToolTip=player; inputList.ToolTip=recorder;
        }

        static string Percent(int peak) { return Math.Round(100.0*peak/32768)+"%"; }

        async void TryAudio(bool listen)
        {
            if(trial!=null) { trial.Cancel(); return; }
            if(checking || closed || listen && sample==null) return;
            var active=listen?replay:test;
            var original=active.Content;
            active.Content=Ui.Row(Ui.Icon("stop",Ui.Accent),Ui.Label("  停止",13,Ui.Accent,true));
            foreach(UIElement row in panel.Children) if(row!=trialRow) row.IsEnabled=false;
            replay.IsEnabled=listen; test.IsEnabled=!listen;
            var work=trial=new CancellationTokenSource();
            try
            {
                if(listen)
                {
                    meter.Text="正在回放试音…";
                    using(var stream=new MemoryStream(sample,false))
                    using(var player=new SoundPlayer(stream))
                    {
                        player.Load();
                        player.Play();
                        try { await Task.Delay(SoundTrial.Seconds*1000,work.Token); }
                        finally { player.Stop(); }
                    }
                    meter.Text="已回放，可重新试音";
                }
                else
                {
                    ClearSample();
                    meter.Text="正在试音…";
                    var sources=Settings.Audible;
                    var options=new Recording { Sources=sources,PlaybackId=Settings.PlaybackId,MicrophoneId=Settings.MicrophoneId };
                    options.SetGain(Sound.System,Settings.Gain(Sound.System));
                    options.SetGain(Sound.Microphone,Settings.Gain(Sound.Microphone));
                    int speakerPeak=0,micPeak=0;
                    sample=await Task.Run(()=>SoundTrial.Record(options,work.Token,(now,system,voice)=>{
                        speakerPeak=Math.Max(speakerPeak,system); micPeak=Math.Max(micPeak,voice);
                        Dispatcher.BeginInvoke(new Action(()=>{
                            if(closed || trial!=work) return;
                            meter.Text=String.Format("{0:F1} 秒",now/(double)SoundMix.Rate)+
                                ((sources&Sound.System)!=0?"  ·  系统 "+Percent(system):"")+
                                ((sources&Sound.Microphone)!=0?"  ·  麦克风 "+Percent(voice):"");
                        }));
                    }));
                    if(work.IsCancellationRequested) { ClearSample(); work.Token.ThrowIfCancellationRequested(); }
                    bool quietOutput=(sources&Sound.System)!=0 && speakerPeak==0;
                    bool quietMic=(sources&Sound.Microphone)!=0 && micPeak==0;
                    meter.Text=quietOutput && quietMic?"两路都没有检测到声音":quietMic?"麦克风没有声音，请检查设备":
                        quietOutput?"系统没有声音，请检查播放设备":Math.Max(speakerPeak,micPeak)>=32000?"峰值过高，建议调低音量":"已录 3 秒，可点击回放";
                }
            }
            catch(OperationCanceledException) { meter.Text=listen?"已停止回放":"已取消试音"; }
            catch(Exception ex)
            {
                meter.Text=listen?"回放失败":"试音失败";
                if(!closed) Local.Error(this,ex);
            }
            finally
            {
                trial=null; work.Dispose();
                if(closed) ClearSample();
                else
                {
                    active.Content=original;
                    foreach(UIElement row in panel.Children) row.IsEnabled=true;
                    test.IsEnabled=Settings.Audible!=Sound.None;
                    replay.IsEnabled=sample!=null;
                }
            }
        }

        void Refresh(object sender,RoutedEventArgs args)
        {
            bool movie=mp4.IsChecked==true;
            speaker.IsEnabled=movie && output;
            mic.IsEnabled=movie && input;
            speed.Visibility=movie?Visibility.Visible:Visibility.Collapsed;
            hardware.Visibility=movie && codecs.Nvenc?Visibility.Visible:Visibility.Collapsed;
            bool heavy=movie && pixels*Rate>130000000;
            load.Foreground=heavy?Ui.Paint("#A85410"):Ui.Muted;
            load.Text=!movie?"GIF 固定 12 fps，适合短片段。":
                heavy?"大画面负载较高，建议 24 或 30 fps。":
                Rate==60?"60 fps 适合演示快速操作，实际流畅度取决于电脑性能。":
                Rate==24?"24 fps 节省计算资源，适合大画面和静态讲解。":"30 fps 适合日常操作和讲解。";
            speaker.Opacity=speaker.IsEnabled?1:.52;
            mic.Opacity=mic.IsEnabled?1:.52;
            speakerLevel.IsEnabled=(Sources&Sound.System)!=0;
            micLevel.IsEnabled=(Sources&Sound.Microphone)!=0;
            playbackList.IsEnabled=speakerLevel.IsEnabled;
            inputList.IsEnabled=micLevel.IsEnabled;
            SelectAudio();
            ResetTrial();
            trialRow.Visibility=movie && (output || input)?Visibility.Visible:Visibility.Collapsed;
            speakerLevel.Opacity=speakerLevel.IsEnabled?1:.4;
            micLevel.Opacity=micLevel.IsEnabled?1:.4;
            hint.Text=!movie?(codecs.Mp4?"GIF 不支持声音。需要声音时请选择 MP4。":"当前 FFmpeg 缺少 libx264 或 MP4 封装，仅可录制 GIF。"):
                !codecs.Audio?"当前 FFmpeg 没有 AAC 编码器，只能录制无声视频。":
                Sources==Sound.None?(!output && !input?"未找到可用音源，本次只录画面。":"本次只录画面。勾选音源可同时录音。"):
                Sources==(Sound.System|Sound.Microphone)?"两路混合为一条音轨。建议戴耳机，避免麦克风重复收音。":
                "拖动滑块调音量，点百分比复位。未勾选的音源不会启动。";
            Destination=FilePath.ChangeExtension(Destination,movie?".mp4":".gif");
            file.Text=FilePath.GetFileName(Destination);
            folder.Text=FilePath.GetDirectoryName(Destination);
            folder.ToolTip=file.ToolTip=Destination;
        }

        void Browse()
        {
            var dialog=new Microsoft.Win32.SaveFileDialog { Title="选择录制保存位置",
                Filter=mp4.IsChecked==true?"MP4 视频|*.mp4":"GIF 动图|*.gif",
                FileName=file.Text,InitialDirectory=folder.Text,AddExtension=true,OverwritePrompt=false };
            if(dialog.ShowDialog(this)!=true) return;
            if (!String.Equals(FilePath.GetExtension(dialog.FileName),FilePath.GetExtension(Destination),StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this,"扩展名与录制格式不符，请在录制设置中选择 MP4 或 GIF。",Title); return;
            }
            SetDestination(dialog.FileName);
        }

        internal void SetDestination(string name)
        {
            Destination=name;
            Refresh(this,null);
        }

        async void Start()
        {
            if(checking || trial!=null || closed) return;
            checking=true;
            panel.IsEnabled=false;
            hint.Text="正在检查所选设备、编码器和保存位置…";
            try
            {
                string path=Destination;
                int fps=Rate;
                bool audio=Sources!=Sound.None;
                bool prefer=mp4.IsChecked==true && hardware.IsChecked==true;
                Settings.Hardware=await Task.Run(()=>{
                    // Open the chosen endpoints paused. Only a trial or recording starts capture.
                    if(audio) using(var probe=new SoundMix(delegate{},Settings)) probe.Open(true);
                    return Movie.CheckDestination(path,fps,audio,(int)extent.Width,(int)extent.Height,prefer);
                });
                Settings.HardwareFallback=prefer && !Settings.Hardware;
            }
            catch(Exception ex)
            {
                if(!closed)
                {
                    hint.Text="选区已保留。请检查设备、格式和保存位置，再试一次。";
                    Local.Error(this,ex);
                }
                return;
            }
            finally { panel.IsEnabled=true; checking=false; }
            if(closed) return;
            if(penKey.IsChecked==true)
            {
                var handle=new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if(!Local.RegisterPenKey(handle))
                {
                    penKey.IsChecked=false;
                    hint.Text="画笔快捷键已被占用，已改用控制条画笔。请再次点开始录制。";
                    return;
                }
                Local.UnregisterHotKey(handle,Local.PenKeyId);
            }
            Settings.PenKey=penKey.IsChecked==true;
            Settings.Path=Destination; Settings.Rate=Rate;
            Settings.Pointer=Pointer; Settings.Halo=Pointer && halo.IsChecked==true; Settings.Sources=Sources;
            DialogResult=true;
        }
    }
}
