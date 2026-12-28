using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace Shizhen
{
    internal enum Job { Edit, Quick, Compare, Record, Long }

    internal partial class Home
    {
        readonly List<CaptureRecord> recent = new List<CaptureRecord>();
        readonly Stack<Action> removed=new Stack<Action>();
        System.Windows.Threading.DispatcherTimer removalTimer;
        readonly List<Pin> pins = new List<Pin>();
        internal readonly List<BitmapSource> picked=new List<BitmapSource>();
        bool selecting;
        Hotkeys hotkeys;
        OptionsWindow settings;
        BitmapSource baseline, closedPin;
        List<Rect> shields=new List<Rect>();
        Rect sameArea = Rect.Empty;
        Forms.NotifyIcon tray;
        System.Drawing.Icon icon;
        IntPtr handle;
        bool closing, busy;
        CaptureStrip live;
        string lastMovie;
        int lastRate=30;
        System.Threading.CancellationTokenSource waiting;
        Options preferences=new Options();
        bool savedOptions;
        bool CanLaunch { get { return !closing && !busy && IsEnabled; } }

        void Attach()
        {
            SourceInitialized += (s,e) => {
                handle = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(handle).AddHook(Hotkey);
                try
                {
                    preferences=Options.Read(Options.PathName);
                    savedOptions=File.Exists(Options.PathName);
                }
                catch (Exception) { preferences.Private=true; Notice("设置读取失败，已暂时关闭历史并使用默认快捷键。"); }
                hotkeys=new Hotkeys((id,flags,code)=>Local.RegisterHotKey(handle,id,flags,code),
                    id=>Local.UnregisterHotKey(handle,id));
                RegisterShortcuts();
                if(preferences.Private) RenderHistory();
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                    new Action(()=>{ if(!closing) Tray(); }));
            };
            Activated+=(s,e)=>{
                if(CanLaunch && retryKeys.Visibility==Visibility.Visible) RegisterShortcuts();
            };
            AllowDrop = true;
            DragOver += (s,e) => {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            Drop += (s,e) => {
                if (!CanLaunch || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null && paths.Length > 0) LoadFiles(paths,false);
            };
            PreviewKeyDown += (s,e) => {
                if (!CanLaunch) return;
                if (Keyboard.Modifiers == ModifierKeys.Control)
                {
                    if(e.Key==Key.Z && removed.Count!=0) { if(!e.IsRepeat) UndoRemoval(); e.Handled=true; }
                    if(e.Key==Key.A && recent.Count>0) { SelectAll(); e.Handled=true; }
                    if(!selecting && recent.Count>0)
                    {
                        if(e.Key==Key.C) { Recopy(recent[0].Picture); e.Handled=true; }
                        if(e.Key==Key.S) { SaveRecent(recent[0].Picture); e.Handled=true; }
                    }
                    if (e.Key == Key.V) { Paste(); e.Handled=true; }
                    if (e.Key == Key.T) { Paste(true); e.Handled=true; }
                    if (e.Key == Key.O) { Open(); e.Handled=true; }
                    if (e.Key == Key.OemComma && !e.IsRepeat) { Preferences(); e.Handled=true; }
                }
                if(e.Key==Key.Delete && Keyboard.Modifiers==ModifierKeys.None && !e.IsRepeat)
                {
                    if(selecting) RemoveRecent(null);
                    else
                    {
                        var cards=thumbnails.Children.Cast<Border>();
                        var card=cards.FirstOrDefault(c=>c.IsMouseOver) ?? cards.FirstOrDefault(c=>c.IsKeyboardFocusWithin);
                        if(card!=null) RemoveRecent(((CaptureRecord)card.Tag).Picture);
                    }
                    e.Handled=true;
                }
                if(e.Key==Key.Escape) { if(selecting) ToggleSelection(); else Hide(); e.Handled=true; }
            };
            StateChanged += (s,e) => { if (WindowState==WindowState.Minimized) Hide(); };
            Closing += (s,e) => {
                if (closing) return;
                if (busy && waiting == null)
                {
                    e.Cancel=true; Notice("请先完成或关闭当前编辑窗口。"); return;
                }
                if ((pins.Count>0 || recent.Count>0 || closedPin != null || baseline != null) &&
                    MessageBox.Show(this,"退出后会清空本次截图和贴图。已保存的文件不受影响。\n要退出吗？", "退出拾帧",
                        MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No) != MessageBoxResult.Yes)
                { e.Cancel=true; return; }
                closing=true; CancelDelay(); ExpireRemovals();
                foreach (Pin p in pins.ToArray()) p.Close();
                if(hotkeys!=null) hotkeys.Close();
                if (tray!=null) { tray.Visible=false; tray.ContextMenuStrip.Dispose(); tray.Dispose(); }
                if (icon!=null) icon.Dispose();
            };
        }

        public void Wake()
        {
            if (closing) return;
            if (waiting!=null) CancelDelay();
            if (busy) return;
            if (WindowState == WindowState.Minimized) WindowState=WindowState.Normal;
            Show(); Activate();
        }

        void Tray()
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("打开拾帧",null,(s,e) => Wake());
            foreach(Job job in new[]{Job.Edit,Job.Quick,Job.Record,Job.Long,Job.Compare})
            {
                Job choice=job;
                menu.Items.Add(Options.Commands[(int)job],null,(s,e)=>BeginCapture(choice,0,true));
            }
            menu.Items.Add("剪贴板图片贴到屏幕",null,(s,e)=>Paste(true));
            menu.Items.Add("取消倒计时 / 完成录制",null,(s,e) => { if(live!=null) live.Finish(); else CancelDelay(); });
            menu.Items.Add("回放与裁剪录屏…",null,(s,e) => ReviewMovie());
            menu.Items.Add("恢复中断的录屏…",null,(s,e) => RecoverMovie());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("恢复贴图操作",null,(s,e) => ReleasePins());
            menu.Items.Add("找回刚关闭的贴图",null,(s,e) => RestorePin());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出拾帧",null,(s,e) => Close());
            icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
            tray = new Forms.NotifyIcon { Text="拾帧 · 单击打开",ContextMenuStrip=menu,Icon=icon,Visible=true };
            tray.MouseClick += (s,e) => { if (e.Button==Forms.MouseButtons.Left) Wake(); };
        }

        void Notice(string message)
        {
            status.Text = message;
            if (!IsVisible && tray != null && !closing)
                tray.ShowBalloonTip(1700,"拾帧",message,Forms.ToolTipIcon.Info);
        }

        void ResetFooter()
        {
            status.Text="退出后清空本次记录";
            UpdateClear();
            restore.Visibility = closedPin == null ? Visibility.Collapsed : Visibility.Visible;
            release.Visibility = pins.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        void RegisterShortcuts()
        {
            hotkeys.Apply(preferences,delegate{},true);
            UpdateShortcuts();
        }

        void UpdateShortcuts()
        {
            string conflict=null;
            for(int i=0;i<keys.Length;i++)
            {
                bool blocked=preferences.Enabled(i) && !hotkeys.Bound(i);
                keys[i].Text=preferences.Label(i)+(blocked?" 已占用":"");
                keys[i].ToolTip=keys[i].Text;
                if(blocked && conflict==null) conflict=preferences.Label(i);
            }
            if(conflict!=null) Notice(conflict+" 被占用，释放后重试或点右上角改键。");
            else if(retryKeys.Visibility==Visibility.Visible) Notice("快捷键已可用。");
            retryKeys.Visibility=conflict==null?Visibility.Collapsed:Visibility.Visible;
        }

        IntPtr Hotkey(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled)
        {
            if(msg!=0x312 || hotkeys==null) return IntPtr.Zero;
            int index=hotkeys.Command(w.ToInt32(),l.ToInt64());
            if(index<0) return IntPtr.Zero;
            handled=true;
            if(settings!=null)
            {
                // RegisterHotKey consumes our existing chords before WPF sees PreviewKeyDown.
                if(settings.IsActive) settings.RecordExisting(preferences.Prefix[index],preferences.Key[index]);
            }
            else if(live!=null || waiting!=null || CanLaunch)
                Dispatcher.BeginInvoke(new Action(()=>{
                    if(live!=null) live.Finish();
                    else if(waiting!=null) CancelDelay();
                    else if(CanLaunch) BeginCapture((Job)index,0,fromHotkey:true);
                }));
            return IntPtr.Zero;
        }

        void CancelDelay() { if (waiting!=null) waiting.Cancel(); }

        async Task CountDown(int seconds,System.Threading.CancellationToken token)
        {
            if(seconds>0)
            {
                var label = Ui.Label("",14,Ui.White,true);
                label.Margin=new Thickness(18,0,12,0);
                var timer = new Window {
                    WindowStyle=WindowStyle.None, ShowActivated=false, ShowInTaskbar=false, ResizeMode=ResizeMode.NoResize,
                    Topmost=true, Background=Ui.Dark, SizeToContent=SizeToContent.WidthAndHeight,
                    WindowStartupLocation=WindowStartupLocation.CenterScreen, Content=Ui.Row(label,
                        Ui.Command("close","取消延时截图",CancelDelay))
                };
                bool finished=false;
                timer.Closing+=(s,e)=> { if(!finished) { e.Cancel=true; Dispatcher.BeginInvoke(new Action(CancelDelay)); } };
                timer.Show();
                try
                {
                    for(int i=seconds;i>0;i--)
                    {
                        label.Text=i+" 秒后截图";
                        await Task.Delay(1000,token);
                    }
                }
                finally { finished=true; timer.Close(); }
            }
        }

        async void BeginCapture(Job job, int delaySeconds, bool fromMenu=false, bool fromHotkey=false)
        {
            if (!CanLaunch) return;
            busy = true;
            bool startedHere = IsVisible && IsActive, prior = IsVisible;
            bool opened=false;
            Pin[] visible = pins.Where(p => p.IsVisible).ToArray();
            try
            {
                if(job==Job.Record)
                {
                    var codecs=await Task.Run(()=>EncoderInfo.Get());
                    if(!codecs.Mp4)
                    {
                        if(!codecs.Gif) codecs.Check(false,false);
                        if(MessageBox.Show(this,"当前 FFmpeg 不支持 libx264 或 MP4 封装。继续录制无声 GIF 吗？",
                            "录制格式受限",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
                    }
                }
                var recorded = baseline;
                bool compare = job == Job.Compare && recorded != null;
                Rect bounds = compare ? sameArea : Local.Desktop;
                if(prior) Hide();
                foreach (var p in visible) p.Hide();
                if(delaySeconds>0)
                {
                    using (var wait = new System.Threading.CancellationTokenSource())
                    {
                        waiting = wait;
                        try { await CountDown(delaySeconds,wait.Token); }
                        finally { waiting=null; }
                    }
                }
                // A hidden tray hotkey can freeze the screen immediately. For visible UI,
                // let the menu close and wait for composition instead of a fixed delay.
                if(prior || visible.Length!=0 || fromMenu || delaySeconds>0)
                {
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                    if(Local.DwmFlush()!=0) await Task.Delay(100);
                }
                if (closing) return;
                // Resolve snap targets during the image transfer. Capture immediately on the
                // calling thread so scheduling a worker can never change which frame is frozen.
                var windows=compare?null:Task.Run(()=>Local.Candidates(bounds));
                var shot = Local.Capture(bounds);
                if(compare) Compare(recorded,Photos.MatchCovers(shot,shields),shields.Count>0);
                else
                {
                    bool copied=ShowEditor(shot,bounds,job,windows:windows);
                    // Leave the paste destination in front after a successful global shortcut.
                    if(fromHotkey && copied) prior=false;
                }
                opened=true;
            }
            catch (OperationCanceledException) { if (!closing) Notice("已取消延时截图。"); }
            catch (Exception ex) { Local.Error(this,ex); }
            finally
            {
                busy=false;
                if (!closing)
                {
                    foreach (var p in visible) if (pins.Contains(p)) { p.ShowActivated=false; p.Show(); }
                    if (prior && (!opened || !preferences.StayHidden)) { ShowActivated=startedHere; Show(); if (startedHere) Activate(); }
                }
            }
        }

        bool ShowEditor(BitmapSource image, Rect display, Job job,bool generated=false,Task<List<Rect>> windows=null)
        {
            bool copied=false;
            var record=display.IsEmpty ? recent.Find(r=>r.Picture==image) : null;
            var editor = record==null ? new Editor(image,display,job,generated:generated) :
                new Editor(record.Background,display,job,record.Marks);
            if (!display.IsEmpty)
            {
                editor.LastArea=sameArea;
                // Snapping is optional. A slow window list must never hold up free selection.
                if(windows!=null) editor.Loaded+=async (s,e)=>{
                    List<Rect> targets;
                    try { targets=await windows; }
                    catch(Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(ex);
                        if(editor.IsVisible) Notice("暂时无法吸附窗口，请拖动框选。");
                        return;
                    }
                    if(editor.IsVisible) editor.SetWindows(targets);
                };
            }
            editor.ColorCopied=hex=>status.Text="已复制色值  "+hex;
            editor.Output = (photo,mode,area) => {
                copied=mode==Finish.Copy || mode==Finish.SaveCopy;
                if (mode==Finish.Pin || mode==Finish.Trace) PinPhoto(photo,mode==Finish.Trace ? area : Rect.Empty);
                if (!area.IsEmpty && (!preferences.Private || mode==Finish.Compare))
                {
                    baseline=photo;
                    shields=editor.Covers;
                    sameArea=area;
                }
                if (!preferences.Private) Remember(editor.Document(photo)); else RenderHistory();
                status.Text = (mode==Finish.Trace?"原位叠图已穿透，点右侧恢复":mode==Finish.Pin?"已贴图":mode==Finish.Copy?"已复制":mode==Finish.SaveCopy?"已保存并复制":mode==Finish.Save?"已保存":"已设定基准图，再按同区对比查看变化")
                    + "  ·  " + photo.PixelWidth + " × " + photo.PixelHeight;
                if (mode==Finish.Compare && !IsVisible) Notice(status.Text);
            };
            editor.ShowDialog();
            if (!editor.LiveArea.IsEmpty)
            {
                var strip = new CaptureStrip(editor.LiveArea,editor.MovieSettings);
                live=strip;
                try { strip.ShowDialog(); } finally { live=null; }
                if (strip.Failure!=null) { Local.Error(this,strip.Failure); return false; }
                if (strip.Saved) SavedMovie(editor.MovieSettings.Path,strip,editor.MovieSettings.Rate);
                if (!String.IsNullOrEmpty(strip.Warning)) MessageBox.Show(strip.Warning,strip.Title,MessageBoxButton.OK,MessageBoxImage.Warning);
                if (strip.Result!=null) copied=ShowEditor(strip.Result,Rect.Empty,Job.Edit,true);
            }
            if (job==Job.Compare && baseline!=null) RenderHistory();
            return copied;
        }

        void Edit(BitmapSource image,bool generated=false)
        {
            if (!CanLaunch) return;
            busy=true;
            try { ShowEditor(image,Rect.Empty,Job.Edit,generated); }
            catch (Exception ex) { Local.Error(this,ex); }
            finally { busy=false; }
        }

        void Compare(BitmapSource before, BitmapSource after, bool covered=false)
        {
            var window = new CompareWindow(before,after,covered);
            window.Remember = Remember;
            window.ShowDialog();
        }

        void DemoCompare() { CompareModal(Scenery.Landscape(false),Scenery.Landscape(true)); }

        void CompareModal(BitmapSource before,BitmapSource after)
        {
            if (!CanLaunch) return;
            busy=true;
            try { Compare(before,after); }
            finally { busy=false; }
        }

        internal void Remember(BitmapSource photo) { Remember(new CaptureRecord(photo)); }

        internal void Remember(CaptureRecord record)
        {
            // A new item may evict an older one. Never resurrect an evicted record via undo.
            ExpireRemovals();
            if (preferences.Private) { RenderHistory(); return; }
            recent.RemoveAll(r=>r.Picture==record.Picture);
            recent.Insert(0,record);
            while (recent.Count>1 && (recent.Count>12 || recent.Sum(item=>item.Pixels)>32000000))
                recent.RemoveAt(recent.Count-1);
            RenderHistory();
        }

        void ReviewMovie()
        {
            if(!CanLaunch) return;
            busy=true;
            try
            {
                string file=lastMovie;
                int fps=lastRate;
                if(!File.Exists(file) || !file.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase) ||
                    (Keyboard.Modifiers&ModifierKeys.Shift)!=0)
                {
                    var choose=new Microsoft.Win32.OpenFileDialog {Title="选择录制的 MP4",Filter="录屏视频|*.mp4",CheckFileExists=true};
                    if(choose.ShowDialog(this)!=true) return;
                    file=choose.FileName; fps=30;
                }
                using(var input=File.OpenRead(file))
                {
                    var header=new byte[8];
                    if(input.Read(header,0,8)!=8 || System.Text.Encoding.ASCII.GetString(header,4,4)!="ftyp")
                        throw new InvalidDataException("请选择有效的 MP4 录屏。");
                }
                var view=new Playback(file,fps) {Owner=this};
                view.ShowDialog();
                if(view.Saved!=null) SavedMovie(view.Saved,null,view.SavedRate);
            }
            catch(Exception ex) { Local.Error(this,ex); }
            finally { busy=false; }
        }

        async void RecoverMovie()
        {
            if(!CanLaunch) return;
            busy=true;
            try
            {
                var choose=new Microsoft.Win32.OpenFileDialog {Title="在原录屏目录中选择未完成的 MP4",
                    Filter="拾帧录屏片段|*.partial.mp4|其他 MP4|*.mp4",CheckFileExists=true};
                if(choose.ShowDialog(this)!=true) return;
                var save=new Microsoft.Win32.SaveFileDialog { Title="另存恢复的录屏，原文件会保留",
                    FileName="拾帧恢复 "+DateTime.Now.ToString("yyyy-MM-dd HHmmss")+".mp4",
                    Filter="MP4 视频|*.mp4",InitialDirectory=Path.GetDirectoryName(choose.FileName),OverwritePrompt=false };
                if(save.ShowDialog(this)!=true) return;
                string input=choose.FileName,output=save.FileName;
                status.Text="正在恢复可读取的片段…";
                await Task.Run(()=>Movie.Recover(input,output));
                SavedMovie(output);
                Notice("已另存可恢复的片段。请检查结尾，原文件仍保留。");
            }
            catch(Exception ex)
            {
                status.Text="未能恢复。原文件仍保留。";
                Local.Error(this,ex);
            }
            finally { busy=false; }
        }

        internal void SavedMovie(string path,CaptureStrip strip=null,int fps=30)
        {
            string summary="";
            if(strip!=null && strip.Timeline>0)
            {
                int held=strip.Timeline-strip.Captured;
                summary=String.Format("  ·  采样 {0} 帧  ·  {1:F1} fps  ·  画面保持 {2:P1}",strip.Captured,strip.AverageRate,(double)held/strip.Timeline);
            }
            if(!preferences.Private)
            {
                lastMovie=path;
                lastRate=fps;
                reveal.ToolTip=lastMovie+summary;
                reveal.Visibility=Visibility.Visible;
                RenderHistory();
            }
            Notice("录制已保存"+summary+(preferences.Private?"":"  ·  "+Path.GetFileName(path)));
        }

        void RevealMovie()
        {
            if(!CanLaunch || lastMovie==null) return;
            if(!File.Exists(lastMovie))
            {
                ForgetMovie(); RenderHistory(); Notice("录制文件已移动或删除。"); return;
            }
            try
            {
                string explorer=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                var spec=new System.Diagnostics.ProcessStartInfo(explorer,"/select,\""+lastMovie+"\"") {UseShellExecute=false};
                using(System.Diagnostics.Process.Start(spec)) { }
            }
            catch(Exception ex) { Local.Error(this,ex); }
        }

        void ForgetMovie()
        {
            lastMovie=null;
            lastRate=30;
            reveal.ToolTip=null;
            reveal.Visibility=Visibility.Collapsed;
        }

        internal void Forget()
        {
            ExpireRemovals();
            ForgetMovie();
            recent.Clear();
            baseline = closedPin = null; shields.Clear();
            sameArea=Rect.Empty;
            ResetFooter(); RenderHistory();
        }

        void Clear()
        {
            if (MessageBox.Show(this, "清空内存中的最近图片、录屏路径、已关贴图和对比基准？\n屏幕上的贴图和已保存文件会保留。",
                "清空本次记录",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)==MessageBoxResult.OK)
                Forget();
        }

        void Recopy(BitmapSource photo)
        {
            try { Local.Copy(photo); Notice("图片已复制。"); }
            catch (Exception ex) { Local.Error(this,ex); }
        }

        void SaveRecent(BitmapSource photo)
        {
            if (!CanLaunch) return;
            busy=true;
            try { if (Local.Save(this,photo)) Notice("图片已保存。"); }
            catch(Exception ex) { Local.Error(this,ex); }
            finally { busy=false; }
        }

        internal void RemoveRecent(BitmapSource photo)
        {
            if(!CanLaunch || preferences.Private || photo==null && (!selecting || picked.Count==0)) return;
            // At most 12 references, including the editable marks. No extra pixel buffers.
            var before=recent.ToArray();
            Func<BitmapSource,bool> matches=p=>photo==null?picked.Contains(p):p==photo;
            int n=recent.RemoveAll(item=>matches(item.Picture));
            if(n==0) return;
            var oldPin=matches(closedPin)?closedPin:null;
            var oldBaseline=matches(baseline)?baseline:null;
            var area=sameArea;
            var masks=shields;
            if(oldPin!=null) closedPin=null;
            if(oldBaseline!=null) { baseline=null; shields=new List<Rect>(); sameArea=Rect.Empty; }
            removed.Push(()=>{
                recent.Clear();
                recent.AddRange(before);
                if(closedPin==null) closedPin=oldPin;
                if(oldBaseline!=null && baseline==null) { baseline=oldBaseline; shields=masks; sameArea=area; }
            });
            if(removalTimer==null)
            {
                removalTimer=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromSeconds(10)};
                removalTimer.Tick+=(s,e)=>ExpireRemovals();
            }
            removalTimer.Stop(); removalTimer.Start();
            selecting=false; picked.Clear();
            ResetFooter(); RenderHistory(false);
            Notice("已移除 "+n+" 张记录，文件和贴图已保留。");
        }

        internal void UndoRemoval()
        {
            if(!CanLaunch || preferences.Private || removed.Count==0) return;
            removed.Pop()();
            removalTimer.Stop();
            if(removed.Count!=0) removalTimer.Start();
            selecting=false; picked.Clear();
            ResetFooter(); RenderHistory(false);
            Notice("已恢复刚移除的记录。");
        }

        internal void ExpireRemovals()
        {
            if(removed.Count==0) return;
            removalTimer.Stop();
            removed.Clear();
            undoRemoval.Visibility=Visibility.Collapsed;
            UpdateClear();
        }

        void PinPhoto(BitmapSource photo) { PinPhoto(photo,Rect.Empty); }

        void PinPhoto(BitmapSource photo,Rect align)
        {
            var p=new Pin(photo);
            p.Edit=()=>{
                if (!CanLaunch) return;
                p.Hide();
                try { Edit(photo); }
                finally { if (pins.Contains(p)) { p.ShowActivated=false; p.Show(); } }
            };
            p.NotifyPass=()=>Notice("已开启鼠标穿透。点击主界面或托盘的「恢复贴图操作」取消。");
            p.Closed += (s,e) => {
                pins.Remove(p);
                if (!closing && !preferences.Private) closedPin=photo;
                ResetFooter();
            };
            p.Show(); pins.Add(p);
            ResetFooter();
            if (!align.IsEmpty) p.Align(align);
        }

        void ReleasePins()
        {
            foreach (var p in pins) { p.Pass(false); p.Topmost=true; }
            Notice("可以操作贴图了。");
        }

        void RestorePin()
        {
            if (closedPin==null) { Notice("当前没有可恢复的贴图。"); return; }
            var image = closedPin; closedPin=null; PinPhoto(image);
        }

        void Paste() { Paste(false); }

        void Paste(bool pin)
        {
            try
            {
                if (!CanLaunch) return;
                var data=Clipboard.GetDataObject();
                var image=Local.PastedImage(data);
                if(image!=null) { if(pin) PinPhoto(image); else Edit(image); return; }
                var files=Local.PastedFiles(data);
                if(files==null) { Notice("剪贴板没有图片。可以把文件拖进窗口。"); return; }
                if(pin && files.Length!=1) { Notice("一次只能贴一张图。多张图片请按 Ctrl+V 拼接或对比。"); return; }
                LoadFiles(files,false,pin);
            }
            catch(Exception ex) { Local.Error(this,ex); }
        }

        string[] PickFiles()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title="选择图片，可多选",
                Multiselect=true, CheckFileExists=true,Filter="图片|*"+String.Join(";*",Photos.Extensions)};
            bool previous=busy;
            busy=true;
            try { return dialog.ShowDialog(this)==true ? dialog.FileNames : null; }
            finally { busy=previous; }
        }

        void Open()
        {
            var paths=PickFiles();
            if (paths!=null) LoadFiles(paths,false);
        }

        void LoadFiles(string[] paths,bool across,bool pin=false)
        {
            try
            {
                var list=Photos.OpenMany(paths);
                if(pin) PinPhoto(list[0]);
                else if(list.Count==1) Edit(list[0]);
                else Compose(list,across);
            }
            catch (Exception ex) { Local.Error(this,ex); }
        }

        internal void ToggleSelection()
        {
            selecting=!selecting && recent.Count>=2;
            picked.Clear();
            RefreshSelection();
        }

        internal void SelectAll()
        {
            if(recent.Count==0) return;
            selecting=true;
            picked.Clear();
            picked.AddRange(recent.Select(item=>item.Picture).Reverse());
            RefreshSelection();
        }

        internal void PickRecent(BitmapSource photo)
        {
            if(!selecting || !recent.Any(item=>item.Picture==photo)) return;
            if(!picked.Remove(photo)) picked.Add(photo);
            RefreshSelection();
        }

        void OpenRecent(BitmapSource photo)
        {
            if(!selecting && Keyboard.Modifiers==ModifierKeys.Control && recent.Count>=2) selecting=true;
            if(selecting) PickRecent(photo);
            else Edit(photo);
        }

        void Montage(bool across)
        {
            if(selecting)
            {
                if(picked.Count<2) { Notice("请先点选至少两张截图。"); return; }
                Compose(picked.ToList(),across); return;
            }
            if (recent.Count>=2)
            {
                Compose(recent.Select(item=>item.Picture).Reverse().ToList(),across);
                return;
            }
            string[] paths=PickFiles();
            if (paths==null) return;
            if (paths.Length==1 && recent.Count==1)
            {
                try
                {
                    var pair=new List<BitmapSource>{recent[0].Picture};
                    pair.AddRange(Photos.OpenMany(paths,pair));
                    Compose(pair,across);
                }
                catch (Exception ex) { Local.Error(this,ex); }
            }
            else LoadFiles(paths,across);
        }

        void Compose(List<BitmapSource> photos,bool across)
        {
            var window=new MontageWindow(photos,across) { Owner=this };
            window.AddFiles=PickFiles;
            window.Remember=Remember;
            busy=true;
            try { window.ShowDialog(); } finally { busy=false; }
            if (window.Result!=null) Edit(window.Result,true);
        }

        void Preferences()
        {
            if (!CanLaunch) return;
            busy=true;
            try
            {
                settings=new OptionsWindow(preferences,savedOptions,hotkeys) { Owner=this };
                settings.SaveSettings=(next,keep)=>{
                    if(keep) next.Write(Options.PathName);
                    else if(savedOptions) File.Delete(Options.PathName);
                };
                if(settings.ShowDialog()!=true) return;
                savedOptions=settings.Persist;
                preferences=settings.Value;
                if (preferences.Private) Forget();
                else RenderHistory();
                Notice(savedOptions?"已记住设置。":"本次运行已应用设置。");
                UpdateShortcuts();
            }
            catch(Exception ex) { Local.Error(this,ex); }
            finally { settings=null; busy=false; }
        }
    }
}
