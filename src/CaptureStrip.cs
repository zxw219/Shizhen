using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shizhen
{
    internal sealed partial class CaptureStrip : Window
    {
        readonly Rect bounds;
        readonly string file;
        readonly Recording settings;
        readonly TextBlock message=Ui.Label("",13,Ui.White);
        internal readonly Button finish,pause,undoScroll,axis,inspect;
        readonly StackPanel scrollPanel;
        readonly Image overview,detail;
        readonly TextBlock seamLabel;
        Rect originalDesktop,originalDisplay;
        internal readonly RecordTools tools;
        volatile SoundMix mixer;
        FrameworkElement hintSource;
        readonly DispatcherTimer timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(155) };
        LongShot scroll;
        FrameGrabber grabber;
        volatile bool paused, stop;
        volatile int pauseVersion;
        readonly Stopwatch clock=new Stopwatch();
        bool recording, done, abort;
        int seconds, sampledRate;
        IntPtr penHandle;
        readonly Brush caution=Ui.Paint("#FFBD75");
        public BitmapSource Result;
        public bool Saved;
        public Exception Failure;
        public string Warning;

        public CaptureStrip(Rect area,Recording options)
        {
            bounds=area; settings=options;
            string output=file=options==null?null:options.Path;
            Title=output==null?"拾帧 · 长截图":"拾帧 · 屏幕录制";
            Width=output==null?670:818; Height=56;
            FontFamily=Ui.Face;
            ResizeMode=ResizeMode.NoResize; WindowStyle=WindowStyle.None;
            Topmost=true; ShowActivated=false; ShowInTaskbar=false;
            Background=Ui.Dark;
            var bar=new DockPanel { Margin=new Thickness(10,5,10,5), Background=Ui.Dark };
            var mark=Ui.Icon(output==null?"scroll":"video",Ui.Paint(output==null?"#71DFC2":"#FF8382"),22);
            mark.Margin=new Thickness(5,0,10,0);
            bar.Children.Add(mark);
            finish=Ui.Command(output==null?"accept":"stop",output==null?"完成并打开编辑器":"停止并保存",Finish,output==null?"完成":"停止",Ui.White,
                output==null?Ui.Accent:Ui.Paint("#CB354A"));
            pause=Ui.Command("pause","暂停或继续",TogglePause,"暂停");
            var controls=Ui.Row(pause,finish,Ui.Command("close","取消并丢弃",Cancel));
            if(output==null)
            {
                undoScroll=Ui.Command("undo","撤回最后一段并暂停  Ctrl+Z",UndoScroll,"撤回");
                undoScroll.IsEnabled=false;
                controls.Children.Insert(0,undoScroll);
                axis=Ui.Command("compare","第一段拼接前可切换向下或向右",()=>{
                    scroll.SwitchDirection();
                    ScrollStatus(); RefreshPreview();
                },"改向右",Ui.White,Ui.Accent);
                axis.Visibility=Visibility.Collapsed;
                controls.Children.Insert(0,axis);
                overview=new Image { Stretch=Stretch.None };
                detail=new Image { Stretch=Stretch.None };
                seamLabel=Ui.Label("",12,Ui.Quiet,true);
                scrollPanel=Ui.Row(PreviewBox(overview,Ui.Label("完整长图",12,Ui.Quiet,true),164),
                    PreviewBox(detail,seamLabel,458));
                scrollPanel.HorizontalAlignment=HorizontalAlignment.Center;
                scrollPanel.Visibility=Visibility.Collapsed;
                scrollPanel.Height=214;
                inspect=Ui.Command("eye","预览整张长图和最后的拼接处",TogglePreview,"预览");
                inspect.IsEnabled=false;
                controls.Children.Insert(0,inspect);
            }
            else
            {
                tools=new RecordTools(area,settings,Expand);
                tools.Ink.Failed=ex=>{
                    Warning="录制画笔不可用，已停止录制并尝试保留文件。"+ex.Message;
                    Finish();
                };
                tools.Toggle.IsEnabled=tools.MixButton.IsEnabled=false;
                controls.Children.Insert(0,tools.Actions);
            }
            DockPanel.SetDock(controls,Dock.Right); bar.Children.Add(controls);
            bar.Children.Add(message);
            bar.Height=46;
            var stack=new StackPanel { Width=Width };
            stack.Children.Add(bar);
            Content=new Viewbox {Child=stack,StretchDirection=StretchDirection.DownOnly};
            if (tools==null)
            {
                stack.Children.Add(scrollPanel);
                ToolTipOpening+=(s,e)=>{ if(scroll!=null && !paused) e.Handled=true; };
            }
            else
            {
                stack.Children.Add(tools.Mixer); stack.Children.Add(tools.Palette); stack.Children.Add(tools.TextRow);
                // WPF normally displays tooltips in a separate, capturable popup.
                ToolTipOpening+=(s,e)=>{
                    if(!recording) return;
                    hintSource=e.OriginalSource as FrameworkElement;
                    e.Handled=true;
                    UpdateStatus();
                };
            }
            bar.MouseLeftButtonDown+=(s,e)=>{ if (e.LeftButton==MouseButtonState.Pressed && excluded) DragMove(); };
            PreviewKeyDown+=(s,e)=>{
                if(recording && tools.Note.IsKeyboardFocusWithin && e.Key!=Key.Escape)
                {
                    if(e.Key==Key.Enter)
                    {
                        if(tools.Revising) tools.UpdateText();
                        else tools.Toggle.Focus();
                        e.Handled=true;
                    }
                    return;
                }
                if(e.OriginalSource is Slider && (e.Key==Key.Left || e.Key==Key.Right || e.Key==Key.Up || e.Key==Key.Down)) return;
                if(scroll!=null && e.Key==Key.Z && Keyboard.Modifiers==ModifierKeys.Control) { UndoScroll(); e.Handled=true; return; }
                if(recording && !stop && tools.Toggle.IsEnabled && tools.KeyPressed(e.Key,Keyboard.Modifiers)) { e.Handled=true; return; }
                if(e.Key==Key.Escape) Cancel();
                else if(e.Key==Key.Enter && !(e.OriginalSource is Button)) Finish();
            };
            Loaded+=Start;
            Closing+=BeforeClose;
            Closed+=(s,e)=>{
                UnbindPen();
                timer.Stop();
                if(grabber!=null) grabber.Dispose();
                if(tools!=null) tools.Ink.Close();
            };
        }

        void BindPen()
        {
            if(!settings.PenKey || !tools.Toggle.IsEnabled) return;
            var handle=new WindowInteropHelper(this).Handle;
            if(!Local.RegisterPenKey(handle)) return;
            penHandle=handle;
            HwndSource.FromHwnd(handle).AddHook(PenPressed);
        }

        IntPtr PenPressed(IntPtr window,int msg,IntPtr w,IntPtr l,ref bool handled)
        {
            if(msg==0x312 && w.ToInt32()==Local.PenKeyId && recording && !stop)
            {
                handled=true;
                tools.SetPainting(!tools.Painting);
            }
            return IntPtr.Zero;
        }

        void UnbindPen()
        {
            if(penHandle==IntPtr.Zero) return;
            Local.UnregisterHotKey(penHandle,Local.PenKeyId);
            penHandle=IntPtr.Zero;
        }

        bool excluded;
        void Expand()
        {
            Height=tools==null ? 56+(scrollPanel.Visibility==Visibility.Visible?scrollPanel.Height:0) :
                56+(tools.Painting?45:0)+(tools.Mixing?45:0)+(tools.Writing?45:0);
            if(!IsLoaded) return;
            double scale=PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
            var display=Local.DisplayFor(bounds);
            var size=new Size(Math.Ceiling(Width*scale),Math.Ceiling(Height*scale));
            var position=PointToScreen(new Point());
            position.Y=Layout.Clamp(position.Y,display.Top,display.Bottom-size.Height);
            position.X=Layout.Clamp(position.X,display.Left,display.Right-size.Width);
            if(!excluded) position=Layout.Dock(bounds,size,display,12);
            Local.Place(this,new Rect(position,size));
        }

        internal void UpdateStatus()
        {
            int time=Volatile.Read(ref seconds);
            int actual=Volatile.Read(ref sampledRate);
            bool slow=actual>0 && actual*5<settings.Rate*4 && !paused && !stop;
            message.Foreground=slow?caution:Ui.White;
            message.Text=stop?"正在生成文件…":(paused?"已暂停":slow?"补帧中":"录制中")+
                String.Format("  {0:00}:{1:00}  ·  {2} fps",time/60,time%60,actual>0?actual:settings.Rate);
            if(settings.PenKey && penHandle==IntPtr.Zero && time<3 && !stop)
                message.Text="画笔键不可用，请用控制条";
            if(hintSource!=null && hintSource.IsMouseOver && hintSource.ToolTip!=null && !stop)
            {
                string label=hintSource.ToolTip.ToString();
                int separator=label.IndexOf("  ",StringComparison.Ordinal);
                message.Text=separator>0?label.Substring(0,separator):label;
            }
            else hintSource=null;
            tools.Levels(mixer,paused || stop);
        }
        async void Start(object sender,RoutedEventArgs e)
        {
            try
            {
                excluded=Local.Exclude(this);
                double scale=PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
                originalDesktop=Local.Desktop;
                Rect display=originalDisplay=Local.DisplayFor(bounds);
                Width=Math.Min(Width,Math.Floor(display.Width/scale));
                var size=new Size(Math.Ceiling(Width*scale),Math.Ceiling(Height*scale));
                var control=new Rect(Layout.Dock(bounds,size,display,12),size);
                if (!excluded && control.IntersectsWith(bounds))
                    throw new InvalidOperationException("当前系统无法把控制条从录制中排除。请缩小选区，给控制条留出位置。");
                if(tools!=null) tools.Ink.Indicate(true);
                Local.Place(this,control);
                if (file==null)
                {
                    if(!excluded) inspect.Visibility=Visibility.Collapsed;
                    message.Text="准备长截图，请稍候";
                    finish.IsEnabled=pause.IsEnabled=false;
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    if(Local.DwmFlush()!=0) await Task.Delay(160);
                    if(done) return;
                    grabber=new FrameGrabber(bounds);
                    BeginScroll(grabber.NextImage());
                    timer.Tick+=Scroll;
                    timer.Start();
                    return;
                }
                pause.IsEnabled=false;
                for(int i=2;i>0;i--)
                {
                    message.Text=i+" 秒后开始  ·  "+(settings.Sources==Sound.None?"仅画面":settings.Audible==Sound.None?"已静音":"含声音");
                    await Task.Delay(1000);
                    if(done) return;
                }
                recording=true; pause.IsEnabled=true;
                tools.Toggle.IsEnabled=excluded && tools.Ink.Excluded;
                tools.MixButton.IsEnabled=excluded;
                if(!excluded) tools.MixButton.ToolTip="系统无法隐藏控制条，请在录制前调节音量";
                if(!tools.Toggle.IsEnabled)
                {
                    tools.Toggle.ToolTip="系统无法排除画笔层，绘制已停用";
                    ToolTipService.SetShowOnDisabled(tools.Toggle,true);
                }
                BindPen();
                tools.Ink.Indicate(false);
                timer.Interval=TimeSpan.FromMilliseconds(100);
                timer.Tick+=(s,args)=>UpdateStatus();
                UpdateStatus(); timer.Start();
                await Task.Run(new Action(Record));
                Saved=!abort;
                recording=false; done=true;
                Close();
            }
            catch(Exception ex) { recording=false; Fail(ex); }
        }

        void Record()
        {
            // Keep the last accepted frame intact while the next capture is in flight.
            using(var first=new FrameGrabber(bounds))
            using(var second=new FrameGrabber(bounds))
                RecordFrames(slot=>DisplayChanged()?null:(slot==0?first:second).NextPixels(tools.Pointer,tools.Halo));
        }

        internal void RecordFrames(Func<int,byte[]> nextFrame)
        {
            int rate=settings.Rate;
            bool withSound=settings.Sources!=Sound.None;
            using (var movie=new Movie(file,(int)bounds.Width,(int)bounds.Height,rate,withSound))
            using (var sound=withSound?new SoundMix(movie.WriteSound,settings):null)
            {
                if(abort) return;
                if(stop) throw new InvalidOperationException("停止得太快，没有录到画面。");
                if(sound!=null) { sound.Open(paused); mixer=sound; }
                int observed=0;
                byte[] previous=null;
                int written=0,samples=0,slot=0;
                double since=0;
                while(!stop)
                {
                    double elapsed;
                    int version;
                    bool waiting;
                    lock(clock)
                    {
                        if(stop) break;
                        waiting=paused;
                        version=pauseVersion;
                        if(!waiting) clock.Start();
                        elapsed=clock.Elapsed.TotalSeconds;
                    }
                    // An entire pause can fit inside one blocked grab or encoder write.
                    if(sound!=null && observed!=version)
                        sound.Poll((long)(elapsed*SoundMix.Rate),true);
                    observed=version;
                    if(waiting) { Thread.Sleep(12); continue; }
                    if(sound!=null)
                    {
                        long now=(long)(elapsed*SoundMix.Rate);
                        sound.Poll(now);
                        sound.Flush(Math.Min(now,(long)written*SoundMix.Rate/rate));
                    }
                    if(written>elapsed*rate) { Thread.Sleep(4); continue; }
                    byte[] bytes;
                    try { bytes=nextFrame(slot); }
                    catch(System.Runtime.InteropServices.ExternalException ex)
                    {
                        if(written==0) throw;
                        Warning="无法继续获取画面，已提前结束录制。"+ex.Message;
                        break;
                    }
                    if(bytes==null) { Warning="显示器布局变化，录制已提前结束。"; break; }
                    var marks=tools.Ink.Frame;
                    lock(clock)
                    {
                        if(stop || paused || version!=pauseVersion) continue;
                        elapsed=clock.Elapsed.TotalSeconds;
                    }
                    int target=(int)Math.Floor(elapsed*rate)+1;
                    if(target-written>rate*2)
                    {
                        Warning="编码速度跟不上画面，已提前结束录制。请缩小选区或关闭高负载程序后重试。";
                        break;
                    }
                    // Use the arrival time, so a delayed grab cannot backdate new pixels or ink.
                    if(sound!=null && written+1<target) sound.Poll((long)(elapsed*SoundMix.Rate));
                    while(previous!=null && written+1<target && !stop && !paused && version==pauseVersion)
                    {
                        movie.Write(previous); written++;
                        if(sound!=null) sound.Flush((long)written*SoundMix.Rate/rate);
                    }
                    if(marks!=null) marks.Blend(bytes);
                    settings.Blackout(bytes);
                    if(stop || paused || version!=pauseVersion) continue;
                    movie.Write(bytes);
                    previous=bytes; slot^=1; written++; samples++;
                    if(elapsed-since>=1)
                    {
                        Volatile.Write(ref sampledRate,Math.Min(rate,(int)Math.Round(samples/(elapsed-since))));
                        since=elapsed; samples=0;
                    }
                    Volatile.Write(ref seconds,written/rate);
                }
                if (abort) return;
                stop=true;
                if (written==0) throw new InvalidOperationException(Warning??"停止得太快，没有录到画面。");
                if(sound!=null)
                {
                    long now=(long)(clock.Elapsed.TotalSeconds*SoundMix.Rate);
                    if(clock.IsRunning) sound.Poll(now);
                    sound.Poll(now,true);
                    sound.Flush((long)written*SoundMix.Rate/rate,true);
                    if(sound.Lost!=Sound.None)
                        Warning+=(sound.Lost==settings.Sources?"所选音源":AudioInput.Label(sound.Lost))+"在录制中断开。断开后的部分已补静音。";
                }
                movie.Finish();
            }
        }

        bool DisplayChanged() { return Local.Desktop!=originalDesktop || Local.DisplayFor(bounds)!=originalDisplay; }

        static StackPanel PreviewBox(Image image,TextBlock label,int width)
        {
            var panel=new StackPanel { Margin=new Thickness(6,0,6,10),Width=width };
            label.Margin=new Thickness(2,0,0,7);
            panel.Children.Add(label);
            var matte=Ui.Box(Ui.Paint("#131624"),7,image,4);
            matte.Height=178;
            panel.Children.Add(matte);
            return panel;
        }

        void TogglePreview()
        {
            if(scroll==null || done) return;
            bool show=scrollPanel.Visibility!=Visibility.Visible;
            scrollPanel.Visibility=show?Visibility.Visible:Visibility.Collapsed;
            inspect.Background=show?Ui.Accent:Brushes.Transparent;
            if(show) RefreshPreview();
            else overview.Source=detail.Source=null;
            Expand();
        }

        void RefreshPreview()
        {
            if(scrollPanel.Visibility!=Visibility.Visible) return;
            seamLabel.Text=scroll.Count==1?"首段局部":"最近拼接处  ·  中央局部";
            overview.Source=scroll.Preview(156,170,false);
            detail.Source=scroll.Preview(450,170,true);
        }

        internal void BeginScroll(BitmapSource first)
        {
            scroll=new LongShot(first);
            ScrollStatus();
            inspect.IsEnabled=finish.IsEnabled=pause.IsEnabled=true;
        }

        void ScrollStatus()
        {
            axis.Visibility=scroll.CanSwitch?Visibility.Visible:Visibility.Collapsed;
            ((TextBlock)((StackPanel)axis.Content).Children[1]).Text=scroll.Across?"改向下":"改向右";
            string direction=scroll.Across?"向右":"向下";
            message.Text=(paused?"已暂停  ·  ":"")+direction+"滚动   ·   "+scroll.Count+" 段   ·   "+scroll.Extent+" px";
        }

        void Scroll(object sender,EventArgs e)
        {
            if (paused || done) return;
            try
            {
                if(DisplayChanged()) throw new InvalidOperationException("显示器布局变化。");
                AppendScroll(grabber.NextPixels());
            }
            catch(Exception ex)
            {
                Warning="采样已中断，保留最后确认的长图。"+ex.Message;
                Finish();
            }
        }

        internal void AppendScroll(byte[] raw)
        {
            if(paused || done) return;
            Joined action=scroll.Append(raw);
            undoScroll.IsEnabled=scroll.CanUndo;
            if(action==Joined.Added) RefreshPreview();
            if(action==Joined.Limit)
            {
                timer.Stop(); pause.IsEnabled=false;
                message.Text="已达长度上限，请完成或撤回。";
            }
            else if(action==Joined.Uncertain) message.Text="未接上，请退回一小段再慢慢滚动";
            else if(action==Joined.Backward) message.Text="正在反向滚动，回到末尾再继续";
            else ScrollStatus();
        }

        void UndoScroll()
        {
            if(done || scroll==null || !scroll.Undo()) return;
            if(!paused) TogglePause();
            undoScroll.IsEnabled=false;
            pause.IsEnabled=true;
            if(grabber!=null && !timer.IsEnabled) timer.Start();
            ScrollStatus(); RefreshPreview();
            message.Text="已退至 "+scroll.Extent+" px，滚回原位置再点继续";
        }

        internal void SetPaused(bool value)
        {
            lock(clock)
            {
                if(value && !paused) { clock.Stop(); pauseVersion++; }
                paused=value;
            }
        }

        internal void RequestStop()
        {
            lock(clock) { clock.Stop(); stop=true; }
        }

        void TogglePause()
        {
            SetPaused(!paused);
            if(tools!=null) tools.Ink.Indicate(paused);
            pause.Content=Ui.Row(Ui.Icon(paused?"play":"pause",Ui.White),Ui.Label(paused?"  继续":"  暂停",13,Ui.White,true));
            if(scroll!=null) ScrollStatus();
            else message.Text=paused?"已暂停":"录制中";
        }

        public void Finish()
        {
            if (done || stop) return;
            if (recording)
            {
                UnbindPen();
                RequestStop();
                finish.IsEnabled=pause.IsEnabled=tools.Actions.IsEnabled=tools.Palette.IsEnabled=tools.Mixer.IsEnabled=false;
                if (tools.Painting) tools.SetPainting(false);
                tools.Ink.Hide();
                message.Text="正在生成文件…";
                return;
            }
            timer.Stop();
            if (scroll!=null)
            {
                try { Result=scroll.Result(); }
                catch(Exception ex) { Failure=ex; }
            }
            done=true; Close();
        }

        void Fail(Exception ex)
        {
            Failure=ex;
            done=true; Close();
        }

        void Cancel()
        {
            if(done || stop) return;
            if (recording || scroll!=null && scroll.Count>1)
            {
                bool wasPaused=paused;
                SetPaused(true);
                if (MessageBox.Show(this,"确认丢弃本次内容？","取消",MessageBoxButton.YesNo,
                    MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)
                { SetPaused(wasPaused); return; }
                abort=true;
            }
            if(recording) Finish();
            else {done=true; Close();}
        }

        void BeforeClose(object sender,CancelEventArgs e)
        {
            if (done) { UnbindPen(); return; }
            e.Cancel=true;
            Dispatcher.BeginInvoke(new Action(Cancel));
        }
    }
}
