using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Shizhen
{
    internal enum Finish { Copy, Pin, Trace, Save, SaveCopy, Compare }
    internal sealed class Editor : Window
    {
        readonly Board board;
        readonly Mark[] initialMarks;
        public CaptureRecord Document(BitmapSource picture) { return new CaptureRecord(picture,board); }
        readonly bool generated;
        internal bool Changed
        {
            get
            {
                return generated || (!board.Desktop && board.Current.Frame!=Photos.Bounds(board.Image)) ||
                    !board.Current.Items.SequenceEqual(initialMarks) || typing.Text.Length>0;
            }
        }
        readonly Canvas chrome = new Canvas();
        readonly Border dock;
        readonly Border badge;
        readonly Border tip;
        readonly Border lens;
        readonly Image zoom = new Image { Width=132,Height=132, Stretch=Stretch.Fill };
        readonly TextBlock hexLabel = Ui.Label("",13,Ui.White,true);
        readonly TextBlock coordinate = Ui.Label("",12,Ui.Quiet);
        readonly TextBlock sizeLabel;
        readonly TextBlock zoomLabel=Ui.Label("",12,Ui.Quiet,true);
        readonly TextBlock help;
        readonly Button undo, redo, erase, duplicate, pick, crop;
        readonly TextBlock toolName=Ui.Label("",12,Ui.Quiet,true), cue=Ui.Label("",12,Ui.Quiet);
        public Rect LastArea = Rect.Empty;
        public List<Rect> Covers { get { return board.Current.Covers(); } }
        public void DetectWindows() { board.Windows=Local.Candidates(desktop); }
        readonly StackPanel style = Ui.Row();
        readonly StackPanel tools = Ui.Row();
        readonly StackPanel actions = Ui.Row();
        readonly StackPanel content = new StackPanel();
        readonly Dictionary<Tool, Button> buttons = new Dictionary<Tool, Button>();
        readonly TextBox typing = new TextBox();
        readonly TextBlock typeWarning=Ui.Label("",12,Ui.Ink,true);
        readonly Rect desktop;
        public Rect LiveArea = Rect.Empty;
        public Recording MovieSettings;
        readonly Job job;
        Point typingAt;
        bool hidden,spacePending;
        Point? toolbarAt;
        Border previewLayer;
        internal ImageView Preview { get; private set; }
        bool completed;
        bool helpOpen;
        string pickedColor;
        public Action<BitmapSource, Finish, Rect> Output = delegate { };
        public Action<string> ColorCopied = delegate { };

        public Editor(BitmapSource source, Rect screen, Job job = Job.Edit,Mark[] saved=null,bool generated=false)
        {
            Title = "拾帧 · 编辑";
            FontFamily = Ui.Face;
            Background = Ui.Dark;
            desktop = screen;
            this.job = job;
            this.generated=generated;
            bool overlay = !screen.IsEmpty;
            board = new Board(source, overlay);
            initialMarks=saved??new Mark[0];
            board.Current.Items.AddRange(initialMarks);
            if (overlay)
            {
                Title = job==Job.Quick ? "拾帧 · 快取" : "拾帧 · 框选";
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                Topmost = true; ShowInTaskbar = false;
                WindowStartupLocation = WindowStartupLocation.Manual;
                SourceInitialized += (s, e) => Local.Place(this, desktop);
            }
            else
            {
                Width = 1056; Height = 744;
                MinWidth = 530; MinHeight = 410;
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
                if (SystemParameters.WorkArea.Width < Width) Width = SystemParameters.WorkArea.Width;
                if (SystemParameters.WorkArea.Height < Height) Height = SystemParameters.WorkArea.Height;
            }
            var grid = new Grid { ClipToBounds = true };
            grid.Children.Add(board);
            grid.Children.Add(chrome);
            Content = grid;
            var names = new [] { "选择 / 移动  V", "矩形  R", "椭圆  O", "箭头  A", "直线  S", "画笔  P",
                                  "荧光笔  H", "橡皮擦  E    拖过标注擦除，保留实色遮挡和马赛克", "步骤编号  N", "文字  T", "马赛克  B    隐私内容建议用实色遮挡", "实色遮挡  M", "聚光  J    框选重点，压暗其余画面" };
            var handle=Ui.Command("grip","拖动工具栏  ·  双击或按 Enter 恢复自动位置",()=>MoveToolbar(null),"",Ui.Quiet);
            handle.Cursor=Cursors.SizeAll; handle.Width=24;
            Point offset=new Point();
            handle.PreviewMouseLeftButtonDown+=(s,e)=>{
                e.Handled=true;
                if(e.ClickCount>1) { MoveToolbar(null); return; }
                offset=e.GetPosition(chrome);
                offset.Offset(-Canvas.GetLeft(dock),-Canvas.GetTop(dock));
                handle.CaptureMouse();
            };
            handle.PreviewMouseMove+=(s,e)=>{
                if(handle.IsMouseCaptured && e.LeftButton==MouseButtonState.Pressed)
                    MoveToolbar(e.GetPosition(chrome)-(Vector)offset);
            };
            handle.PreviewMouseLeftButtonUp+=(s,e)=>{ handle.ReleaseMouseCapture(); e.Handled=true; };
            tools.Children.Add(handle);
            foreach (Tool mode in Enum.GetValues(typeof(Tool)))
            {
                Tool local = mode;
                Button button = Ui.Command(local.ToString().ToLowerInvariant(), names[(int)mode],
                    () => { board.Use(board.Tool == local ? Tool.Pointer : local); board.Focus(); });
                button.Width=30;
                tools.Children.Add(button);
                buttons.Add(local, button);
            }
            crop=Ui.Command("crop","重新裁剪  Q",ToggleCrop);
            tools.Children.Add(crop);
            tools.Children.Add(Ui.Rule());
            undo = Ui.Command("undo", "撤销  Ctrl+Z", () => board.Rewind(false));
            redo = Ui.Command("redo", "重做  Ctrl+Y", () => board.Rewind(true));
            tools.Children.Add(undo); tools.Children.Add(redo);
            pick = Ui.Command("picker", "取色  I   单击像素复制 HEX", () => {
                bool next = !board.Pick; board.Use(Tool.Pointer); board.Pick = next; board.Refresh();
            });
            tools.Children.Add(pick);
            if (overlay)
            {
                actions.Children.Add(Ui.Command("layers","向下或向右滚动长截图  L",()=>StartLive(false)));
                actions.Children.Add(Ui.Command("video","录屏或 GIF  G",()=>StartLive(true)));
            }
            actions.Children.Add(Ui.Command("pin", overlay ? "贴图  Ctrl+T   ·   按 Alt 点击原位半透明贴图" : "贴到屏幕  Ctrl+T",
                () => FinishImage(overlay && (Keyboard.Modifiers & ModifierKeys.Alt)!=0?Finish.Trace:Finish.Pin), "贴图"));
            actions.Children.Add(Ui.Command("save", "保存 PNG  Ctrl+S    保存并复制  Ctrl+Shift+S", SaveImage, "保存"));
            actions.Children.Add(Ui.Command("copy", "复制图片  Enter", () => FinishImage(Finish.Copy), "复制", null, Ui.Accent));
            actions.Children.Add(Ui.Command("close", "退出  Esc", Close));
            toolName.Margin=new Thickness(9,0,13,0);
            style.Children.Add(toolName);
            Ui.PaletteRow(board,style);
            duplicate=Ui.Command("copy","复制选中的标注  Ctrl+D",board.Duplicate,"",Ui.Quiet);
            style.Children.Add(duplicate);
            erase = Ui.Command("trash", "删除选中标注  Delete", board.Remove, "", Ui.Quiet);
            style.Children.Add(erase);
            cue.Margin=new Thickness(10,0,2,0);
            style.Children.Add(cue);
            content.Children.Add(style);
            content.Children.Add(Ui.Row(tools,Ui.Rule(),actions));
            dock = Ui.Box(Ui.Dark, 12, content, 5);
            dock.BorderBrush = Ui.Paint("#4F5267"); dock.BorderThickness = new Thickness(1);
            Measure(dock);
            board.ToolbarWidth=dock.DesiredSize.Width;
            sizeLabel = Ui.Label("", 12, Ui.White, true);
            sizeLabel.Margin = new Thickness(9,0,9,0);
            var adjust=Ui.Button("调整精确尺寸和比例  D",sizeLabel,Dimensions);
            adjust.Height=26;
            var info = Ui.Row(adjust);
            if (!overlay)
            {
                var zoomButton=Ui.Button("原始像素 Ctrl+1  /  适合窗口 Ctrl+0",zoomLabel,()=>{
                    if (Math.Abs(board.PixelScale-1)<.001) board.ResetView(); else board.ActualPixels();
                    board.Focus();
                });
                zoomButton.Width=65; zoomButton.Height=26;
                info.Children.Add(zoomButton);
            }
            var check=Ui.Command("eye","检查成图和遮挡  F",TogglePreview,"预览");
            check.Height=26; check.Padding=new Thickness(6,0,6,0);
            info.Children.Add(check);
            var hint = Ui.Command("key", "快捷键  F1", ToggleHelp);
            hint.Height = 26; hint.Width = 30;
            info.Children.Add(hint);
            badge = Ui.Box(Ui.Dark, 6, info, 2);
            help = Ui.Label("", 14, Ui.White);
            help.TextWrapping = TextWrapping.Wrap;
            help.TextAlignment = TextAlignment.Center;
            help.LineHeight = 24;
            tip = Ui.Box(Ui.Dark, 12, help, 14);
            tip.IsHitTestVisible = false;
            badge.Visibility = dock.Visibility = tip.Visibility = Visibility.Hidden;
            chrome.Children.Add(dock); chrome.Children.Add(badge); chrome.Children.Add(tip);
            typing.Visibility = Visibility.Collapsed;
            typing.Padding = new Thickness(7);
            typing.AcceptsReturn = true;
            typing.MaxLength = 1000;
            typing.MaxHeight = 190;
            typing.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            typing.TextWrapping = TextWrapping.Wrap;
            typing.BorderBrush = Ui.Accent; typing.BorderThickness = new Thickness(2);
            var lensBody=new StackPanel();
            var detail=new Grid { Width=132, Height=132 };
            RenderOptions.SetBitmapScalingMode(zoom,BitmapScalingMode.NearestNeighbor);
            detail.Children.Add(zoom);
            detail.Children.Add(new Rectangle {Stroke=Ui.White,StrokeThickness=2,Width=14,Height=14});
            detail.Children.Add(new Rectangle {Stroke=Ui.Ink,StrokeThickness=1,Width=11,Height=11});
            lensBody.Children.Add(detail);
            hexLabel.Margin=new Thickness(3,6,0,3);
            coordinate.Margin=new Thickness(3,0,0,0);
            lensBody.Children.Add(hexLabel); lensBody.Children.Add(coordinate);
            lens=Ui.Box(Ui.Dark,10,lensBody,8);
            lens.IsHitTestVisible=false; lens.Visibility=Visibility.Collapsed;
            chrome.Children.Add(lens);
            board.MouseMove+=(s,e)=>ShowLens(e.GetPosition(board));
            board.MouseRightButtonUp+=(s,e)=>{
                if(helpOpen) ToggleHelp();
                else if(board.Busy || board.Tool!=Tool.Pointer || board.Active>=0 || board.Pick || board.Crop) board.Cancel();
                else if(board.Ready) ToggleCrop();
                else Close();
                e.Handled=true;
            };
            board.MouseLeave+=(s,e)=>lens.Visibility=Visibility.Collapsed;
            board.PreviewMouseDown+=(s,e)=>{ if(!overlay) spacePending=false; };
            Deactivated+=(s,e)=>spacePending=false;
            PreviewKeyUp+=(s,e)=>{
                if(!board.Pick) lens.Visibility=Visibility.Collapsed;
                if(e.Key==Key.Space && spacePending)
                {
                    spacePending=false;
                    if(!board.Busy && !typing.IsKeyboardFocusWithin) { hidden=!hidden; UpdateChrome(); }
                    e.Handled=true;
                }
            };
            chrome.Children.Add(typing);
            typeWarning.Background=Ui.Paint("#FFCB7F");
            typeWarning.Padding=new Thickness(8,6,8,6);
            typeWarning.Visibility=Visibility.Collapsed;
            typeWarning.IsHitTestVisible=false;
            chrome.Children.Add(typeWarning);
            typing.TextChanged+=(s,e)=>typeWarning.Visibility=Visibility.Collapsed;
            PreviewMouseDown+=(s,e)=>{
                if(typing.Visibility!=Visibility.Visible || typing.IsMouseOver || StopTyping(true)) return;
                typing.Focus(); e.Handled=true;
            };
            typing.LostKeyboardFocus += (s, e) => StopTyping(true);
            board.TypeHere = BeginText;
            board.Picked = Pick;
            board.Selected = AfterSelection;
            board.DoubleClick = () => FinishImage(Finish.Copy);
            board.Changed += UpdateChrome;
            Loaded += (s, e) => { if (overlay) Local.Place(this, desktop); Activate(); board.Focus(); UpdateChrome(); };
            PreviewKeyDown += OnKey;
            Closing += (s, e) => {
                if (completed || !Changed) return;
                var choice=MessageBox.Show(this, (generated?"这张合成图还没有保存。":"本次编辑尚未保存。")+
                    "\n要先保存 PNG 吗？\n选择“否”会丢弃本次结果，选择“取消”可继续编辑。", "保留本次结果",
                    MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
                e.Cancel=choice!=MessageBoxResult.No;
                // FinishImage may close this window, so wait for the closing event to unwind.
                if(choice==MessageBoxResult.Yes) Dispatcher.BeginInvoke(new Action(()=>FinishImage(Finish.Save)));
            };
        }

        void AfterSelection()
        {
            switch(job)
            {
                case Job.Compare: FinishImage(Finish.Compare); break;
                case Job.Quick: FinishImage(Finish.Copy); break;
                case Job.Record: StartLive(true); break;
                case Job.Long: StartLive(false); break;
            }
        }

        string Instruction()
        {
            switch(job)
            {
                case Job.Compare: return "框选对比区域    ·    画面变化后再次使用同区对比";
                case Job.Quick: return "快取    拖动框选，松手复制";
                case Job.Record: return "框选录屏区域    ·    接下来选择声音和保存位置";
                case Job.Long: return "框选滚动内容  ·  可向下或向右拼接  ·  尽量避开滚动条和固定标题";
                default: return "拖动框选  ·  滚轮切换窗口，单击选中  ·  Ctrl+A 全屏  ·  D 尺寸  ·  F1 帮助  ·  Esc 退出";
            }
        }

        void ToggleHelp() { helpOpen = !helpOpen; UpdateChrome(); }

        void ToggleCrop()
        {
            bool next=!board.Crop;
            board.Use(Tool.Pointer); board.Crop=next; board.Refresh();
        }

        void Dimensions()
        {
            if (board.Busy) return;
            var size=new FrameDialog(Photos.Bounds(board.Image),board.Current.Frame) { Owner=this };
            if(size.ShowDialog()==true) SelectArea(size.Value);
        }

        void SelectArea(Rect area)
        {
            bool fresh=!board.Ready;
            board.Frame(area);
            if(fresh && board.Ready) AfterSelection();
        }

        void BeginText(Point point, string text)
        {
            typingAt = point;
            var p = board.View(point);
            typing.Width = Math.Min(Math.Max(160, ActualWidth - p.X - 10), 360);
            typing.FontSize = Math.Max(12, (14 + board.Weight * 2) * board.Scale);
            typing.Text = text;
            Ui.Place(chrome, typing, Math.Max(0, Math.Min(ActualWidth - typing.Width, p.X - 6)),
                Math.Max(0, Math.Min(ActualHeight - 64, p.Y - 6)));
            typing.Visibility = Visibility.Visible;
            typing.Focus(); typing.SelectAll();
        }

        bool StopTyping(bool commit,bool fit=false)
        {
            if (typing.Visibility != Visibility.Visible) return true;
            string text = typing.Text;
            if (commit && !String.IsNullOrWhiteSpace(text))
            {
                double width=board.Active>=0 ? board.Current.Items[board.Active].WrapWidth :
                    Math.Max(14+board.Weight*2,(typing.Width-20)/board.Scale);
                if(!board.EnterText(typingAt,text,width,fit))
                {
                    typeWarning.Text=fit?"选区太小，请缩短文字或按 Esc 取消":"文字放不下，按 Ctrl+Enter 适配或缩短文字";
                    typeWarning.Visibility=Visibility.Visible;
                    Measure(typeWarning);
                    double y=Canvas.GetTop(typing)-typeWarning.DesiredSize.Height-3;
                    if(y<0) y=Canvas.GetTop(typing)+typing.ActualHeight+3;
                    Ui.Place(chrome,typeWarning,Layout.Clamp(Canvas.GetLeft(typing),0,ActualWidth-typeWarning.DesiredSize.Width),
                        Layout.Clamp(y,0,ActualHeight-typeWarning.DesiredSize.Height));
                    return false;
                }
            }
            typing.Visibility = Visibility.Collapsed;
            typing.Text = "";
            typeWarning.Visibility=Visibility.Collapsed;
            return true;
        }

        internal string Sample(Point point, bool magnify)
        {
            Rect frame=board.Ready?board.Current.Frame:Photos.Bounds(board.Image);
            point=Layout.Limit(point,frame);
            int x=(int)Math.Min(point.X,frame.Right-1), y=(int)Math.Min(point.Y,frame.Bottom-1);
            int radius=magnify?5:0;
            var tile=Photos.Render(radius*2+1,radius*2+1,dc=>{
                dc.PushTransform(new TranslateTransform(radius-x,radius-y));
                Photos.Draw(dc,board.Image,board.Current); dc.Pop();
            });
            Color c=Photos.Pixel(tile,radius,radius);
            if (magnify)
            {
                zoom.Source=tile;
                if(board.Desktop) { x+=(int)desktop.X; y+=(int)desktop.Y; }
                coordinate.Text=x+" , "+y+"  px";
            }
            return String.Format("#{0:X2}{1:X2}{2:X2}",c.R,c.G,c.B);
        }

        void ShowLens(Point at)
        {
            if (board.Marking || (!board.Pick && (Keyboard.Modifiers & ModifierKeys.Alt)==0))
            { lens.Visibility=Visibility.Collapsed; return; }
            hexLabel.Text=Sample(board.ImagePoint(at),true)+"   C";
            lens.Visibility=Visibility.Visible;
            Measure(lens);
            Size size=lens.DesiredSize;
            double x=at.X+24, y=at.Y+24;
            if(x+size.Width>board.ActualWidth) x=at.X-size.Width-24;
            if(y+size.Height>board.ActualHeight) y=at.Y-size.Height-24;
            Ui.Place(chrome,lens,Math.Max(0,x),Math.Max(0,y));
        }

        void Pick(Point point)
        {
            try
            {
                pickedColor=Sample(point,false);
                Clipboard.SetText(pickedColor);
                board.Use(Tool.Pointer);
                ColorCopied(pickedColor);
                if (!board.Ready) { completed=true; Close(); }
            }
            catch (Exception ex) { Local.Error(this, ex); }
        }

        Rect WorkingArea()
        {
            var viewport = new Rect(board.RenderSize);
            if (!board.Desktop || PresentationSource.FromVisual(board)==null) return viewport;
            var region = board.Ready ? board.Current.Frame : Photos.Bounds(board.Image);
            region.Offset(desktop.TopLeft.X, desktop.TopLeft.Y);
            Rect screen = Local.DisplayFor(region);
            screen.Offset(-desktop.X,-desktop.Y);
            var available = Rect.Intersect(board.View(screen), viewport);
            return available.IsEmpty ? viewport : available;
        }

        static void Measure(FrameworkElement item)
        {
            item.InvalidateMeasure();
            item.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        }

        void LayoutRows(double width)
        {
            bool compact = width < board.ToolbarWidth;
            if ((tools.Parent == content) == compact) return;
            ((Panel)tools.Parent).Children.Remove(tools);
            ((Panel)actions.Parent).Children.Remove(actions);
            content.Children.Clear();
            content.Children.Add(style);
            if (compact)
            {
                content.Children.Add(tools);
                content.Children.Add(actions);
                actions.HorizontalAlignment = HorizontalAlignment.Right;
            }
            else content.Children.Add(Ui.Row(tools, Ui.Rule(), actions));
        }

        internal void MoveToolbar(Point? position)
        {
            toolbarAt=position;
            UpdateChrome();
        }

        void UpdateChrome()
        {
            lens.Visibility=Visibility.Collapsed;
            if (board.ActualWidth < 32 || board.ActualHeight < 32) return;
            if(board.Marking)
            {
                dock.Visibility=badge.Visibility=Visibility.Hidden;
                return;
            }
            Rect avail = WorkingArea();
            if (avail.Width > 30 && avail.Height > 30) avail.Inflate(-10,-10);
            bool ready = board.Ready;
            dock.Visibility = (ready && !hidden && !board.Busy) ? Visibility.Visible : Visibility.Hidden;
            badge.Visibility = ready && !hidden ? Visibility.Visible : Visibility.Hidden;
            bool showHelp = helpOpen || (!ready && !board.Busy);
            tip.Visibility = showHelp ? Visibility.Visible : Visibility.Hidden;
            if (showHelp)
            {
                help.Text = helpOpen ?
                    "V 选择和移动    Ctrl+D 复制标注    R 矩形    O 椭圆    A 箭头    S 直线    P 画笔    E 橡皮擦    H 高亮    J 聚光    N 序号    T 文字    B 马赛克    M 遮挡\n" +
                    "Shift 拖动  正方形、正圆或 45° 箭头    右键退回工具 / 重选    Q 裁剪    D 尺寸    Ctrl+A 全选    方向键微调    Ctrl+Z 撤销    Ctrl+Y 重做    Delete 删除    I 取色    Alt 放大镜\n" +
                    (board.Desktop?"L 长截图    G 录屏 / GIF    C 取当前位置颜色    Alt+R 上次区域    Alt+T 原位叠图\n":"Ctrl+1 原始像素    Ctrl+0 适合窗口    滚轮缩放    中键拖动或按住空格拖动\n") +
                    "[ / ] 或 Ctrl+滚轮 调线宽    F 预览成图    Enter 复制    Ctrl+S 保存    Ctrl+Shift+S 保存并复制    Ctrl+T 贴图    空格显隐工具栏    拖六点移动    F1 收起帮助" :
                    Instruction();
                tip.MaxWidth = Math.Max(100, avail.Width);
                Measure(tip);
                Ui.Place(chrome, tip, avail.X + (avail.Width-tip.DesiredSize.Width)/2, avail.Top + 10);
            }
            if (!ready || hidden) return;
            Rect frame = board.Current.Frame;
            var vr = board.View(frame);
            sizeLabel.Text = String.Format("{0:0} × {1:0} px", frame.Width, frame.Height)
                + (board.Crop ? "    拖动重选" : board.Pick ? "    单击取色" : pickedColor == null ? "" : "    已复制 " + pickedColor);
            zoomLabel.Text=Math.Round(100*board.PixelScale)+"%";
            Measure(badge);
            var info = badge.DesiredSize;
            double iy = vr.Top - info.Height - 8;
            if (iy < avail.Top) iy = vr.Top + 8;
            Ui.Place(chrome, badge, Layout.Clamp(vr.Left, avail.Left, avail.Right - info.Width),
                Layout.Clamp(iy,avail.Top,avail.Bottom-info.Height));
            if (board.Busy) return;
            LayoutRows(avail.Width);
            foreach (var pair in buttons)
                pair.Value.Background = pair.Key == board.Tool && !board.Pick && !board.Crop ? Ui.Accent : Brushes.Transparent;
            crop.Background = board.Crop ? Ui.Accent : Brushes.Transparent;
            pick.Background = board.Pick ? Ui.Accent : Brushes.Transparent;
            undo.IsEnabled = board.CanUndo; redo.IsEnabled = board.CanRedo;
            bool active = board.Active >= 0;
            Tool tool=board.StyledTool;
            style.Visibility=active || tool!=Tool.Pointer ? Visibility.Visible : Visibility.Collapsed;
            duplicate.Visibility=erase.Visibility=active?Visibility.Visible:Visibility.Collapsed;
            toolName.Text=buttons[tool].ToolTip.ToString().Split(' ')[0];
            cue.Text=active?"方向键微调  ·  Delete 删除":
                tool==Tool.Eraser?"拖过标注擦除  ·  保留实色遮挡和马赛克":
                tool==Tool.Cover?(board.Desktop?"按 G 录屏时全程固定遮挡":"拖动遮住隐私  ·  导出后无法还原"):
                tool==Tool.Mosaic?"实色遮挡更适合保护隐私  M":
                tool==Tool.Highlighter?"拖动框选高亮范围":
                tool==Tool.Spotlight?"可框多处重点  ·  隐私请用 M":
                tool==Tool.Text?"Shift + Enter 换行":tool==Tool.Step?"单击连续编号":
                tool==Tool.Pen?"单击画点  ·  拖动画线":
                tool==Tool.Box?"按住 Shift 画正方形":tool==Tool.Oval?"按住 Shift 画正圆":"按住 Shift 对齐角度";
            cue.Visibility=active && avail.Width<750?Visibility.Collapsed:Visibility.Visible;
            dock.LayoutTransform=Transform.Identity;
            // Reserve room for the palette on the outside edge so the tools stay under the cursor.
            var showStyle=style.Visibility;
            style.Visibility=Visibility.Hidden;
            // Reflow can run during a resize, before WPF has measured the new children.
            content.InvalidateMeasure();
            Measure(dock);
            if(dock.DesiredSize.Width>avail.Width)
            {
                double scale=avail.Width/dock.DesiredSize.Width;
                dock.LayoutTransform=new ScaleTransform(scale,scale);
                Measure(dock);
            }
            Size full=dock.DesiredSize;
            var place=Layout.Dock(vr,full,avail,12);
            bool above=place.Y+full.Height<=vr.Top ||
                (place.Y+full.Height>=avail.Bottom-.1 && place.Y<vr.Bottom);
            if ((content.Children[0]==style)!=above)
            {
                content.Children.Remove(style);
                content.Children.Insert(above?0:content.Children.Count,style);
            }
            style.Visibility=showStyle;
            content.InvalidateMeasure();
            Measure(dock);
            if (above) place.Y+=full.Height-dock.DesiredSize.Height;
            if(toolbarAt.HasValue)
                place=Layout.Move(new Rect(toolbarAt.Value,dock.DesiredSize),new Vector(),avail).TopLeft;
            Ui.Place(chrome, dock, place.X, place.Y);
            if (new Rect(place, dock.DesiredSize).IntersectsWith(new Rect(Canvas.GetLeft(badge), Canvas.GetTop(badge), info.Width, info.Height)))
                badge.Visibility = Visibility.Hidden;
        }

        // Only the flattened crop is displayed. The same bitmap is used for copy, save and pin.
        internal void TogglePreview()
        {
            var root=(Grid)Content;
            if(Preview!=null)
            {
                root.Children.Remove(previewLayer);
                previewLayer=null; Preview=null;
                board.Visibility=chrome.Visibility=Visibility.Visible;
                if(board.IsVisible) board.Focus();
                UpdateChrome();
                return;
            }
            if(!board.Ready || board.Busy) return;
            if(!StopTyping(true)) return;
            BitmapSource photo;
            try { photo=Photos.Flatten(board.Image,board.Current); }
            catch(Exception ex) { Local.Error(this,ex); return; }
            var view=new ImageView(photo,Covers);
            var panel=new DockPanel { Background=Ui.Dark };
            if(board.Desktop)
            {
                Rect area=WorkingArea();
                panel.Margin=new Thickness(area.Left,area.Top,board.ActualWidth-area.Right,board.ActualHeight-area.Bottom);
            }
            var header=new DockPanel { Margin=new Thickness(12,9,12,9) };
            header.Children.Add(Ui.Command("previous","返回编辑  F / Esc",TogglePreview,"返回编辑",Ui.White,Ui.Paint("#3A4056")));
            var export=Ui.Row(Ui.Command("pin","将完整图片贴到屏幕  Ctrl+T",()=>FinishImage(Finish.Pin)),
                Ui.Command("save","保存完整图片  Ctrl+S    保存并复制  Ctrl+Shift+S",SaveImage,"保存"),
                Ui.Command("copy","复制完整图片  Ctrl+C / Enter",()=>FinishImage(Finish.Copy),"复制",Ui.White,Ui.Accent));
            DockPanel.SetDock(export,Dock.Right);
            header.Children.Add(export);
            var title=Ui.Label("成图预览    "+photo.PixelWidth+" × "+photo.PixelHeight+" px",14,Ui.White,true);
            title.Margin=new Thickness(14,0,6,0);
            header.Children.Add(title);
            DockPanel.SetDock(header,Dock.Top); panel.Children.Add(header);

            var footer=new DockPanel { Margin=new Thickness(12,9,12,9) };
            var ratio=Ui.Label("",13,Ui.White,true); ratio.Width=60; ratio.TextAlignment=TextAlignment.Center;
            var tools=Ui.Row(Ui.Button("原始像素  Ctrl+1",ratio,view.ActualPixels),
                Ui.Command("fit","适合窗口  Ctrl+0 / 双击",view.Reset,"全图"));
            DockPanel.SetDock(tools,Dock.Right); footer.Children.Add(tools);
            var count=Ui.Label("",13,Ui.White,true);
            if(view.RegionCount>0)
            {
                var nav=Ui.Row(Ui.Command("previous","上一处遮挡  ←",()=>view.Visit(-1)),count,
                    Ui.Command("next","下一处遮挡  →",()=>view.Visit(1)));
                nav.Margin=new Thickness(0,0,8,0); footer.Children.Add(nav);
            }
            bool mosaic=board.Current.Items.Any(m=>m.Tool==Tool.Mosaic && m.Bounds.IntersectsWith(board.Current.Frame));
            var cue=Ui.Label(view.RegionCount>0?"左右键逐处检查遮挡，放大只影响预览。":"滚轮缩放，拖动查看。按 F 返回继续编辑。",12,Ui.Quiet);
            if(mosaic)
            {
                cue.Foreground=Ui.Paint("#FFCB7F");
                cue.Text="马赛克可能保留细节";
                var solid=Ui.Command("lock","将当前选区内所有马赛克改成实色遮挡，返回编辑后可撤销",delegate{},"改实色",Ui.Ink,Ui.Paint("#FFCB7F"));
                solid.Margin=new Thickness(0,0,10,0);
                solid.Click+=(s,e)=>{
                    try
                    {
                        board.Solidify();
                        view.ShowSingle(Photos.Flatten(board.Image,board.Current),Covers);
                        solid.Visibility=Visibility.Collapsed;
                        cue.Text="已改实色。返回编辑后可按 Ctrl+Z 撤销。";
                        cue.Foreground=Ui.Quiet;
                    }
                    catch(Exception ex) { TogglePreview(); Local.Error(this,ex); }
                };
                footer.Children.Add(solid);
            }
            cue.TextWrapping=TextWrapping.Wrap; footer.Children.Add(cue);
            DockPanel.SetDock(footer,Dock.Bottom); panel.Children.Add(footer);
            panel.Children.Add(view);
            view.ViewChanged=()=>{
                RenderOptions.SetBitmapScalingMode(view,view.PixelScale>=2?BitmapScalingMode.NearestNeighbor:BitmapScalingMode.Linear);
                ratio.Text=Math.Round(view.PixelScale*100,view.PixelScale<.1?1:0)+"%";
                count.Text=view.Region<0?view.RegionCount+" 处遮挡":"遮挡 "+(view.Region+1)+" / "+view.RegionCount;
            };
            Preview=view;
            previewLayer=new Border {Background=Ui.Dark,Child=panel};
            root.Children.Add(previewLayer);
            board.Visibility=chrome.Visibility=Visibility.Hidden;
            spacePending=false;
            if(view.IsVisible) view.Focus();
        }

        void PreviewKey(Key key,bool ctrl,KeyEventArgs e)
        {
            if (ctrl && key==Key.C || key==Key.Enter && !(Keyboard.FocusedElement is Button)) FinishImage(Finish.Copy);
            else if(ctrl && key==Key.S) { if(!e.IsRepeat) SaveImage(); }
            else if(ctrl && key==Key.T) FinishImage(Finish.Pin);
            else if(ctrl && (key==Key.D1 || key==Key.NumPad1)) Preview.ActualPixels();
            else if(ctrl && (key==Key.D0 || key==Key.NumPad0)) Preview.Reset();
            else if(key==Key.Left || key==Key.Right) Preview.Visit(key==Key.Left?-1:1);
            else if(key==Key.Escape || key==Key.F && !ctrl) { if(!e.IsRepeat) TogglePreview(); }
            else return;
            e.Handled=true;
        }

        void StartLive(bool movie)
        {
            if (!board.Desktop || !board.Ready || board.Busy) return;
            if(!StopTyping(true)) return;
            if (!movie && board.Current.Items.Count>0)
            {
                MessageBox.Show(this,"长截图会重新获取屏幕，已画的标注和遮挡无法跟随滚动。请先保存或撤销标注。","保留当前编辑");
                return;
            }
            Rect area=board.Current.Frame;
            if((area.Width<64 || area.Height<96) && (movie || area.Width<96 || area.Height<64))
            {
                MessageBox.Show(this,movie?"请扩大选区至至少 64 × 96 像素。":"滚动方向至少 96 像素，另一边至少 64 像素。",Title); return;
            }
            if (movie)
            {
                try
                {
                    var codecs=EncoderInfo.Get();
                    if(!codecs.Mp4 && !codecs.Gif) codecs.Check(false,false);
                    var dialog=new RecordDialog(area,AudioInput.Devices(Sound.System),AudioInput.Devices(Sound.Microphone),
                        codecs,new Recording(board.Current)) { Owner=this };
                    if (dialog.ShowDialog()!=true) return;
                    MovieSettings=dialog.Settings;
                }
                catch(Exception ex) { Local.Error(this,ex); return; }
            }
            area.Offset(desktop.X,desktop.Y);
            LiveArea=area; completed=true; Close();
        }

        void SaveImage()
        {
            FinishImage((Keyboard.Modifiers&ModifierKeys.Shift)!=0?Finish.SaveCopy:Finish.Save);
        }

        void FinishImage(Finish mode)
        {
            if (!board.Ready || board.Busy || completed) return;
            if(!StopTyping(true)) return;
            try
            {
                BitmapSource image = Preview==null?Photos.Flatten(board.Image,board.Current):Preview.Output();
                if (mode == Finish.Copy) Local.Copy(image);
                if ((mode==Finish.Save || mode==Finish.SaveCopy) && !Local.Save(this,image)) return;
                if(mode==Finish.SaveCopy)
                {
                    try { Local.Copy(image); }
                    catch(Exception ex)
                    {
                        mode=Finish.Save;
                        MessageBox.Show(this,"PNG 已保存，但未能复制。\n"+ex.Message,"剪贴板不可用",
                            MessageBoxButton.OK,MessageBoxImage.Warning);
                    }
                }
                Rect screen = board.Current.Frame;
                if (board.Desktop) screen.Offset(desktop.X,desktop.Y);
                else screen = Rect.Empty;
                Output(image, mode, screen);
                completed = true; Close();
            }
            catch (Exception ex) { Local.Error(this,ex); }
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            var key = e.Key;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (Preview!=null) { PreviewKey(key,ctrl,e); return; }
            if (typing.Visibility==Visibility.Visible)
            {
                if (key == Key.Escape || key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
                {
                    e.Handled = true;
                    if(StopTyping(key==Key.Enter,ctrl)) board.Focus(); else typing.Focus();
                }
                return;
            }
            if (e.Key==Key.System && (e.SystemKey==Key.LeftAlt || e.SystemKey==Key.RightAlt))
                ShowLens(Mouse.GetPosition(board));
            if (key == Key.Escape)
            {
                if (helpOpen) ToggleHelp();
                else if (board.Busy || board.Active >= 0 || board.Tool != Tool.Pointer || board.Pick || board.Crop) board.Cancel();
                else Close();
                e.Handled = true; return;
            }
            if (board.Busy) return;
            if (key == Key.F1) { ToggleHelp(); e.Handled = true; return; }
            if (board.Desktop && board.Ready && e.Key==Key.System && e.SystemKey==Key.T)
            { FinishImage(Finish.Trace); e.Handled=true; return; }
            if (e.Key == Key.System && e.SystemKey==Key.R && !LastArea.IsEmpty && board.Desktop)
            {
                var r=LastArea; r.Offset(-desktop.X,-desktop.Y);
                if(Photos.Bounds(board.Image).Contains(r)) SelectArea(r);
                e.Handled=true; return;
            }
            if (key==Key.D && !ctrl) { Dimensions(); e.Handled=true; return; }
            if (key==Key.C && !ctrl) { Pick(board.ImagePoint(Mouse.GetPosition(board))); e.Handled=true; return; }
            if (ctrl && key == Key.A) { SelectArea(Photos.Bounds(board.Image)); e.Handled=true; return; }
            if (!board.Ready) return;
            if (ctrl)
            {
                bool expand=(Keyboard.Modifiers & ModifierKeys.Shift)==0;
                switch (key)
                {
                    case Key.Left: board.Edge(Grip.West,expand); break;
                    case Key.Up: board.Edge(Grip.North,expand); break;
                    case Key.Right: board.Edge(Grip.East,expand); break;
                    case Key.Down: board.Edge(Grip.South,expand); break;
                    case Key.D: board.Duplicate(); break;
                    case Key.C: FinishImage(Finish.Copy); break;
                    case Key.S: if(!e.IsRepeat) SaveImage(); break;
                    case Key.T: FinishImage(Finish.Pin); break;
                    case Key.Z: board.Rewind((Keyboard.Modifiers & ModifierKeys.Shift) != 0); break;
                    case Key.Y: board.Rewind(true); break;
                    case Key.NumPad0: case Key.D0: board.ResetView(); break;
                    case Key.NumPad1: case Key.D1: board.ActualPixels(); break;
                    default: return;
                }
            }
            else
            {
                if ((key == Key.Enter || key == Key.Space) && Keyboard.FocusedElement is Button) return;
                double n = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 10 : 1;
                switch (key)
                {
                    case Key.F: if(!e.IsRepeat) TogglePreview(); break;
                    case Key.Q: ToggleCrop(); break;
                    case Key.L: StartLive(false); break;
                    case Key.G: StartLive(true); break;
                    case Key.V: board.Use(Tool.Pointer); break;
                    case Key.R: board.Use(Tool.Box); break;
                    case Key.O: board.Use(Tool.Oval); break;
                    case Key.A: board.Use(Tool.Arrow); break;
                    case Key.S: board.Use(Tool.Line); break;
                    case Key.B: board.Use(Tool.Mosaic); break;
                    case Key.P: board.Use(Tool.Pen); break;
                    case Key.E: board.Use(Tool.Eraser); break;
                    case Key.OemOpenBrackets: board.ChangeWeight(-1); break;
                    case Key.OemCloseBrackets: board.ChangeWeight(1); break;
                    case Key.H: board.Use(Tool.Highlighter); break;
                    case Key.J: board.Use(Tool.Spotlight); break;
                    case Key.N: board.Use(Tool.Step); break;
                    case Key.T: board.Use(Tool.Text); break;
                    case Key.M: board.Use(Tool.Cover); break;
                    case Key.I: board.Use(Tool.Pointer); board.Pick = true; board.Refresh(); break;
                    case Key.Delete: board.Remove(); break;
                    case Key.Left: board.Nudge(new Vector(-n, 0)); break;
                    case Key.Right: board.Nudge(new Vector(n, 0)); break;
                    case Key.Up: board.Nudge(new Vector(0, -n)); break;
                    case Key.Down: board.Nudge(new Vector(0, n)); break;
                    case Key.Enter: FinishImage(Finish.Copy); break;
                    case Key.Space:
                        // A space-drag pans the file. Only a tap toggles the toolbar.
                        if (!e.IsRepeat) spacePending=true;
                        break;
                    default: return;
                }
            }
            e.Handled = true;
        }
    }
}
