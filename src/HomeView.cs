using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace Shizhen
{
    internal partial class Home : Window
    {
        readonly Border historyHost = new Border();
        readonly TextBlock status = Ui.Label("", 12, Ui.Muted);
        readonly TextBlock background=Ui.Label("后台运行  ▾",12,Ui.Paint("#007661"),true);
        readonly Button backgroundButton;
        readonly TextBlock count = Ui.Label("仅在内存保留", 12, Ui.Muted);
        readonly TextBlock[] keys = new TextBlock[Options.Commands.Length];
        readonly TextBlock delay = Ui.Label("3 秒  ▾",13,Ui.Muted);
        readonly Button clear,choose,joinPicked,undoRemoval,removePicked;
        internal readonly Button comparePicked;
        readonly TextBlock chooseLabel=Ui.Label("多选",13,Ui.Accent,true);
        readonly Dictionary<CaptureRecord,Action> updateCards=new Dictionary<CaptureRecord,Action>();
        readonly Button release;
        readonly Button restore,reveal,retryKeys;
        readonly Grid root = new Grid();
        readonly WrapPanel thumbnails = new WrapPanel();
        readonly ScrollViewer scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        int seconds = 3;

        // These are generated from Scenery at build time. Opening Home need not start
        // a second offscreen rendering pass just to display the logo and illustration.
        static BitmapSource Artwork(string name)
        {
            using(var stream=typeof(Home).Assembly.GetManifestResourceStream("Shizhen."+name+".png"))
            {
                var frame=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                frame.Freeze();
                return frame;
            }
        }

        public Home(bool preview = false)
        {
            Title = "拾帧 "+Program.Version;
            Icon = Artwork("logo");
            FontFamily = Ui.Face; Background = Ui.White;
            UseLayoutRounding = true; SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            Width = Math.Min(932,SystemParameters.WorkArea.Width); Height = Math.Min(648,SystemParameters.WorkArea.Height);
            MinWidth = Math.Min(570,Width); MinHeight = Math.Min(354,Height);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            WindowChrome.SetWindowChrome(this, new WindowChrome {
                CaptionHeight = 0, GlassFrameThickness = new Thickness(0),
                ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(12)
            });
            root.Background = Ui.White;
            // A high-DPI laptop can have less working space than the compact arrangement.
            var viewport=new Border { Child=root };
            viewport.SizeChanged+=(s,e)=>{
                var size=e.NewSize;
                double scale=Math.Min(1,Math.Min(size.Width/760,size.Height/472));
                if(scale>0) root.LayoutTransform=scale<1?new ScaleTransform(scale,scale):Transform.Identity;
            };
            Content=viewport;
            foreach (var size in new [] {54, 224, 62, 54, 0, 53})
                root.RowDefinitions.Add(new RowDefinition { Height = size == 0 ? new GridLength(1,GridUnitType.Star) : new GridLength(size) });

            root.SizeChanged+=(s,e)=>{
                if (!e.HeightChanged) return;
                bool compact=root.ActualHeight<533;
                root.RowDefinitions[1].Height=new GridLength(Layout.Clamp(root.ActualHeight-426,compact?165:185,224));
                root.RowDefinitions[2].Height=new GridLength(compact?52:62);
                root.RowDefinitions[3].Height=new GridLength(compact?40:54);
            };
            var top = new DockPanel { Background = Ui.White, Margin = new Thickness(23,8,12,7) };
            var controls = Ui.Row(
                Ui.Command("play","回放并裁剪最近的 MP4，按住 Shift 选择其他视频",ReviewMovie,"回放裁剪",Ui.Ink),
                Ui.Command("undo","选择未完成的 MP4，另存可读取的片段",RecoverMovie,"恢复录屏",Ui.Ink),
                Separator(),
                Ui.Command("key","快捷键和隐私设置  Ctrl + ,", Preferences,"快捷键",Ui.Ink),
                Separator(),
                Ui.Command("minus","最小化到任务栏，保留托盘和快捷键",Minimize,"",Ui.Muted),
                Ui.Command("close","收起到托盘，继续在后台运行",ToTray,"",Ui.Ink));
            DockPanel.SetDock(controls, Dock.Right);
            top.Children.Add(controls);
            backgroundButton=Ui.Button("后台状态与退出拾帧",background,BackgroundMenu);
            backgroundButton.Padding=new Thickness(9,4,9,4);
            var brand = Ui.Row(new Image { Source=Icon, Width=32, Height=32, Margin = new Thickness(0,0,10,0) },
                Ui.Label("拾帧",20,Ui.Ink,true), Separator(), backgroundButton);
            brand.Background = Brushes.Transparent;
            brand.MouseLeftButtonDown += (s,e) => {
                if (e.ClickCount == 2) WindowState = WindowState == WindowState.Normal ? WindowState.Maximized : WindowState.Normal;
                else if (e.LeftButton == MouseButtonState.Pressed) DragMove();
            };
            top.Children.Add(brand);
            AddRow(0,new Border { Child=top, BorderThickness=new Thickness(0,0,0,1),BorderBrush=Ui.Line });

            for(int i=0;i<keys.Length;i++)
                keys[i]=Ui.Label(preferences.Label(i),i==0?13:12,i==0?Ui.White:Ui.Muted,i==0);
            var entry = new Grid { Margin = new Thickness(24,18,24,16) };
            entry.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.06,GridUnitType.Star) });
            entry.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1,GridUnitType.Star) });
            var primary = Ui.Button("截取屏幕，保留选区编辑", Hero(), () => BeginCapture(Job.Edit,0));
            primary.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            primary.VerticalContentAlignment = VerticalAlignment.Stretch;
            primary.Template=(ControlTemplate)Application.Current.Resources["HeroButton"];
            entry.Children.Add(primary);
            var choices = new UniformGrid { Rows=2,Columns=2,Margin = new Thickness(10,-4,-4,-4) };
            choices.Children.Add(Choice(Job.Quick,"quick","框选后松手即复制","#5345D8","#EEEAFE"));
            choices.Children.Add(Choice(Job.Record,"video","录屏可同时录音、标注，也可以导出无声 GIF","#D33A52","#FFE9ED"));
            choices.Children.Add(Choice(Job.Long,"scroll","向下或向右滚动，自动拼接长图","#047C70","#DDF7F2"));
            choices.Children.Add(Choice(Job.Compare,"compare","对比相同区域前后的变化","#2364B8","#E4F0FF"));
            Grid.SetColumn(choices,1); entry.Children.Add(choices);
            AddRow(1,entry);

            var quick = new UniformGrid { Rows = 1, Columns = 5, Margin = new Thickness(5,4,5,4) };
            var duration = Ui.Button("选择延时秒数",delay,ShowDelay,Ui.Paper);
            duration.Width = 54; duration.Height = 30;
            var timer=Ui.Command("timer","倒计时后开始截图",()=>BeginCapture(Job.Edit,seconds),"延时",Ui.Ink);
            timer.Padding=new Thickness(7,0,7,0);
            var timing=Ui.Row(timer,duration);
            timing.HorizontalAlignment=HorizontalAlignment.Center;
            quick.Children.Add(new Border {Child=timing,BorderBrush=Ui.Line,BorderThickness=new Thickness(0,0,1,0),Margin=new Thickness(2,1,3,1)});
            quick.Children.Add(Utility("paste","粘贴图片",Paste));
            quick.Children.Add(Utility("folder","打开图片",Open));
            quick.Children.Add(Utility("compare","横向拼图",() => Montage(true)));
            quick.Children.Add(Utility("layers","纵向拼图",() => Montage(false),false));
            var shelf = Ui.Box(Ui.White,11,quick);
            shelf.Margin = new Thickness(24,0,24,6); shelf.BorderBrush = Ui.Line; shelf.BorderThickness = new Thickness(1);
            AddRow(2,shelf);

            var caption = new DockPanel { Margin = new Thickness(26,0,24,0) };
            clear = Ui.Button("清空本次截图和对比基准",Ui.Label("清空",13,Ui.Muted),Clear);
            clear.Width = 55; clear.Height = 30;
            choose=Ui.Button("按点选顺序拼图或对比  ·  Ctrl+A 全选",chooseLabel,ToggleSelection,Ui.Soft);
            choose.Width=60; choose.Height=30;
            comparePicked=Ui.Command("compare","对比两张同尺寸图片",()=>{
                if(MontageWindow.CanCompare(picked)) CompareModal(picked[0],picked[1]);
            },"对比",Ui.Accent,Ui.Soft);
            joinPicked=Ui.Command("layers","按点选顺序拼接，可切换方向",()=>Montage(false),"拼图",Ui.White,Ui.Accent);
            joinPicked.Height=comparePicked.Height=30;
            ToolTipService.SetShowOnDisabled(comparePicked,true);
            undoRemoval=Ui.Command("undo","10 秒内撤销删除  Ctrl+Z    新增记录后结束",UndoRemoval,"撤销删除",Ui.Accent,Ui.Soft);
            removePicked=Ui.Command("trash","移除选中的截图  Delete",()=>RemoveRecent(null),"删除",Ui.Paint("#B52B37"),Ui.Paint("#FFEEF0"));
            removePicked.Height=undoRemoval.Height=30;
            var batch=Ui.Row(undoRemoval,comparePicked,joinPicked,removePicked,choose,clear);
            DockPanel.SetDock(batch,Dock.Right); caption.Children.Add(batch);
            var headline = Ui.Label("本次截图",17,Ui.Ink,true); headline.Margin = new Thickness(0,0,12,0);
            caption.Children.Add(Ui.Row(headline,count));
            AddRow(3,caption);
            historyHost.Margin = new Thickness(24,0,24,14);
            historyHost.SizeChanged += (s,e) => { if (e.HeightChanged) ResizeCards(); };
            thumbnails.SizeChanged += (s,e) => { if (e.WidthChanged) ResizeCards(); };
            scroller.Content = thumbnails;
            AddRow(4,historyHost);
            var foot = new DockPanel { Margin = new Thickness(25,6,22,6) };
            var demo = Ui.Button("用自带的示例图练习，按 Shift 试用对比",Ui.Label("试用示例图",13,Ui.Accent,true),
                () => { if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) DemoCompare(); else Edit(Scenery.Landscape(false)); });
            demo.Padding = new Thickness(10,6,10,6);
            release = Ui.Button("恢复所有鼠标穿透的贴图",Ui.Label("恢复贴图操作",13,Ui.Accent,true),ReleasePins);
            release.Padding = new Thickness(10,6,10,6);
            restore = Ui.Button("重开刚关闭的贴图",Ui.Label("找回贴图",13,Ui.Accent,true),RestorePin);
            restore.Padding = new Thickness(10,6,10,6);
            reveal=Ui.Command("folder","在文件夹中显示刚保存的录屏",RevealMovie,"定位录屏",Ui.Accent,Ui.Soft);
            reveal.Visibility=Visibility.Collapsed;
            retryKeys=Ui.Command("replay","重新注册被占用的快捷键",RegisterShortcuts,"重试按键",Ui.Accent,Ui.Soft);
            retryKeys.Visibility=Visibility.Collapsed;
            var footActions = Ui.Row(retryKeys,reveal,restore,release,demo);
            DockPanel.SetDock(footActions,Dock.Right); foot.Children.Add(footActions);
            var shortcut=Ui.Command("pin","将剪贴板图片直接贴到屏幕上  Ctrl+T",()=>Paste(true),"剪贴板贴图   Ctrl+T",Ui.Accent,Ui.Soft);
            DockPanel.SetDock(shortcut,Dock.Left); foot.Children.Add(shortcut);
            status.Margin = new Thickness(13,0,0,0);
            status.SetBinding(ToolTipProperty,new System.Windows.Data.Binding("Text") { Source=status });
            foot.Children.Add(status);
            AddRow(5,new Border { Child = foot, BorderThickness = new Thickness(0,1,0,0), BorderBrush = Ui.Line });
            ResetFooter();
            RenderHistory();
            if(preview) SetBackgroundStatus(true,preferences.Label(0)+" 截图");
            else Attach();
        }

        void AddRow(int row, FrameworkElement item)
        {
            Grid.SetRow(item,row); root.Children.Add(item);
        }

        static Border Separator()
        {
            return new Border { Background = Ui.Line, Width = 1, Height = 20, Margin = new Thickness(14,0,14,0) };
        }

        FrameworkElement Hero()
        {
            var panel = new Grid();
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(.87,GridUnitType.Star) });
            panel.ColumnDefinitions.Add(new ColumnDefinition());
            var keycap = Ui.Box(Ui.Paint("#49FFFFFF"),15,keys[0]);
            keycap.Padding = new Thickness(16,6,16,6);
            keycap.HorizontalAlignment = HorizontalAlignment.Center;
            var label = Ui.Label("截取屏幕",28,Ui.White,true);
            label.Margin = new Thickness(0,7,0,13); label.TextAlignment = TextAlignment.Center;
            var left = new StackPanel { VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Center };
            left.Children.Add(Ui.Icon("shot",Ui.White,42));
            left.Children.Add(label);
            left.Children.Add(keycap);
            panel.Children.Add(new Viewbox { Child=left, StretchDirection=StretchDirection.DownOnly,Margin=new Thickness(5,10,5,10) });
            var preview = new Border { BorderBrush = Ui.White, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6),
                Width=235, Height=137, Background=new ImageBrush(Artwork("landscape")) { Stretch=Stretch.UniformToFill } };
            var page = new Grid { Width=260, Height=161, RenderTransformOrigin=new Point(.5,.5),
                RenderTransform = new RotateTransform(-4) };
            page.Children.Add(preview);
            var corners = new Path { Data = Geometry.Parse("M3,15 V4 H16 M244,4 H257 V15 M3,146 V157 H16 M244,157 H257 V146"),
                    Stroke = Ui.White, StrokeThickness = 3, StrokeLineJoin = PenLineJoin.Round };
            page.Children.Add(corners);
            foreach (var alignment in new [] {VerticalAlignment.Top,VerticalAlignment.Bottom})
                page.Children.Add(new Ellipse { Width=9, Height=9, Fill=Ui.White, Margin=new Thickness(0,8,0,8),
                    HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=alignment });
            var graphic = new Viewbox { Child = page, Margin = new Thickness(0,15,21,15) };
            Grid.SetColumn(graphic,1); panel.Children.Add(graphic);
            return Ui.Box(new LinearGradientBrush(Ui.Paint("#6949E5").Color,Ui.Paint("#342384").Color,35),14,panel);
        }

        Border Choice(Job job, string icon, string tip, string color, string tint)
        {
            var symbol = Ui.Box(Ui.Paint(tint),11,Ui.Icon(icon,Ui.Paint(color),24));
            symbol.Height = symbol.Width = 42;
            symbol.Margin = new Thickness(0,0,12,0);
            var label=Ui.Label(Options.Commands[(int)job],16,Ui.Ink,true);
            label.Margin=new Thickness(0,0,0,4);
            var text=new StackPanel {VerticalAlignment=VerticalAlignment.Center, Width=99};
            text.Children.Add(label); text.Children.Add(keys[(int)job]);
            var body=new Viewbox {Child=Ui.Row(symbol,text),StretchDirection=StretchDirection.DownOnly};
            var button=Ui.Button(label.Text+"  ·  "+tip,body,()=>BeginCapture(job,0));
            button.Padding=new Thickness(6,4,6,4);
            return new Border { Child=button, CornerRadius=new CornerRadius(12), Margin=new Thickness(5),
                BorderBrush=Ui.Line, BorderThickness=new Thickness(1),Background=Ui.White };
        }

        static Border Utility(string icon, string label, Action click, bool line = true)
        {
            return new Border { Child=Ui.Command(icon,icon=="paste"?"粘贴编辑  Ctrl+V    直接贴图  Ctrl+T":label,click,label,Ui.Ink),
                BorderThickness=new Thickness(0,0,line?1:0,0),BorderBrush=Ui.Line,Margin=new Thickness(3,1,3,1) };
        }

        void ResizeCards()
        {
            double width = Math.Max(100, Math.Floor(thumbnails.ActualWidth/3));
            double height=Layout.Clamp(Math.Floor(historyHost.ActualHeight)-54,40,125);
            foreach (Border card in thumbnails.Children)
            {
                card.Width=width-card.Margin.Left-card.Margin.Right;
                ((Grid)card.Child).RowDefinitions[0].Height=new GridLength(height);
            }
        }

        void UpdateClear()
        {
            clear.Visibility=selecting || recent.Count==0 && removed.Count==0 && baseline==null && lastMovie==null && closedPin==null ?
                Visibility.Collapsed:Visibility.Visible;
        }

        void RefreshSelection()
        {
            count.Text=selecting?"已选 "+picked.Count+" 张  ·  按点击顺序排列":
                preferences.Private?"已关闭历史":recent.Count==0?"仅在内存保留":recent.Count+" 张  ·  仅在内存保留";
            UpdateClear();
            choose.Visibility=selecting || recent.Count>=2?Visibility.Visible:Visibility.Collapsed;
            chooseLabel.Text=selecting?"取消":"多选";
            System.Windows.Automation.AutomationProperties.SetName(choose,selecting?"取消多选":"多选截图");
            undoRemoval.Visibility=removed.Count>0?Visibility.Visible:Visibility.Collapsed;
            joinPicked.Visibility=comparePicked.Visibility=removePicked.Visibility=selecting?Visibility.Visible:Visibility.Collapsed;
            removePicked.IsEnabled=picked.Count>0;
            joinPicked.IsEnabled=picked.Count>=2;
            comparePicked.IsEnabled=MontageWindow.CanCompare(picked);
            comparePicked.ToolTip=comparePicked.IsEnabled?"第一张在左，第二张在右":"请点选两张同尺寸图片";
            foreach(var refresh in updateCards.Values) refresh();
        }

        void RenderHistory(bool scrollToFirst=true)
        {
            if(recent.Count<2) { selecting=false; picked.Clear(); }
            else picked.RemoveAll(p=>!recent.Any(item=>item.Picture==p));
            for(int i=thumbnails.Children.Count-1;i>=0;i--)
            {
                var item=(CaptureRecord)((Border)thumbnails.Children[i]).Tag;
                if(recent.Contains(item)) continue;
                thumbnails.Children.RemoveAt(i);
                updateCards.Remove(item);
            }
            if (recent.Count == 0)
            {
                RefreshSelection();
                if(historyHost.Child!=null && historyHost.Child!=scroller) return;
                var empty = new StackPanel { VerticalAlignment=VerticalAlignment.Center };
                var label = Ui.Label("拖入或按 Ctrl + V 粘贴图片，支持多张",15,Ui.Ink,true);
                label.TextAlignment = TextAlignment.Center; label.Margin = new Thickness(0,8,0,5);
                empty.Children.Add(Ui.Icon("pic",Ui.Accent,32));
                empty.Children.Add(label);
                var learn = Ui.Button("使用两张示例图体验对比",Ui.Label("试试拖动分隔线，对比两张样图  →",12,Ui.Accent),DemoCompare);
                learn.Padding = new Thickness(8,4,8,4);
                learn.HorizontalAlignment = HorizontalAlignment.Center;
                empty.Children.Add(learn);
                historyHost.Child = Ui.Box(Ui.Paper,12,empty,6);
                return;
            }
            historyHost.Child = scroller;
            for(int i=0;i<recent.Count;i++)
            {
                var shot=recent[i];
                if(i<thumbnails.Children.Count && ((Border)thumbnails.Children[i]).Tag==shot) continue;
                if(updateCards.ContainsKey(shot))
                {
                    var existing=thumbnails.Children.Cast<Border>().First(child=>child.Tag==shot);
                    thumbnails.Children.Remove(existing);
                    thumbnails.Children.Insert(i,existing);
                    continue;
                }
                BitmapSource photo = shot.Picture;
                var cell = new Grid();
                cell.RowDefinitions.Add(new RowDefinition {Height=new GridLength(125)});
                cell.RowDefinitions.Add(new RowDefinition {Height=new GridLength(40)});
                var thumb = Ui.Button(shot.Marks.Length>0?"单击可调整原标注，Delete 移除":"单击继续编辑，Delete 移除",new Border(),() => OpenRecent(photo),
                    new ImageBrush(photo) { Stretch=Stretch.UniformToFill });
                thumb.ContextMenu=new ContextMenu();
                thumb.ContextMenuOpening+=(s,e)=>FillHistoryMenu(thumb.ContextMenu,shot);
                thumb.ContextMenu.Closed+=(s,e)=>thumb.ContextMenu.Items.Clear();
                cell.Children.Add(thumb);
                if (shot.Marks.Length>0)
                {
                    var note=Ui.Box(Ui.Dark,5,Ui.Label(" 可改标注 ",11,Ui.White,true),3);
                    note.VerticalAlignment=VerticalAlignment.Top; note.HorizontalAlignment=HorizontalAlignment.Left;
                    note.Margin=new Thickness(8); note.IsHitTestVisible=false; cell.Children.Add(note);
                }
                var info = new DockPanel { Margin=new Thickness(8,0,3,0) };
                var row = Ui.Row(Ui.Command("save","保存 PNG",()=>SaveRecent(photo),"",Ui.Ink),
                    Ui.Command("pin","贴图",() => PinPhoto(photo),"",Ui.Ink),
                    Ui.Command("copy","复制",() => Recopy(photo),"",Ui.Ink));
                DockPanel.SetDock(row,Dock.Right); info.Children.Add(row);
                info.Children.Add(Ui.Label(photo.PixelWidth+" × "+photo.PixelHeight,12,Ui.Muted));
                Grid.SetRow(info,1); cell.Children.Add(info);
                var card = Ui.Box(Ui.White,9,cell);
                card.Tag=shot;
                card.BorderBrush=Ui.Line; card.BorderThickness = new Thickness(1); card.Margin = new Thickness(2,0,7,10);
                var number=Ui.Label("",12,Ui.White,true);
                number.TextAlignment=TextAlignment.Center;
                var badge=Ui.Box(Ui.Dark,12,number);
                badge.Height=badge.Width=24;
                badge.BorderThickness=new Thickness(1); badge.BorderBrush=Ui.White;
                badge.VerticalAlignment=VerticalAlignment.Top; badge.HorizontalAlignment=HorizontalAlignment.Right;
                badge.Margin=new Thickness(7); badge.IsHitTestVisible=false;
                cell.Children.Add(badge);
                var remove=Ui.Button("从本次截图移除  Delete    可用 Ctrl+Z 撤销",Ui.Icon("close",Ui.White,17),
                    ()=>RemoveRecent(photo),Ui.Dark);
                remove.Width=remove.Height=28;
                remove.Margin=new Thickness(6); remove.VerticalAlignment=VerticalAlignment.Top;
                remove.HorizontalAlignment=HorizontalAlignment.Right;
                cell.Children.Add(remove);
                string action=thumb.ToolTip.ToString();
                int last=int.MinValue;
                Action refresh=()=>{
                    int index=selecting?picked.IndexOf(photo):-2;
                    if(index==last) return;
                    last=index;
                    bool selected=index>=0;
                    badge.Visibility=selecting?Visibility.Visible:Visibility.Collapsed;
                    remove.Visibility=selecting?Visibility.Collapsed:Visibility.Visible;
                    badge.Background=selected?Ui.Accent:Ui.Dark;
                    number.Text=selected?(index+1).ToString():"+";
                    card.BorderBrush=selected?Ui.Accent:Ui.Line;
                    card.Background=selected?Ui.Soft:Ui.White;
                    thumb.ToolTip=selecting?(selected?"取消选择第 "+(index+1)+" 张":"添加到所选图片末尾"):action;
                    System.Windows.Automation.AutomationProperties.SetName(thumb,(string)thumb.ToolTip+"，"+photo.PixelWidth+" × "+photo.PixelHeight);
                };
                updateCards.Add(shot,refresh);
                thumbnails.Children.Insert(i,card);
            }
            RefreshSelection();
            ResizeCards();
            if(scrollToFirst) scroller.ScrollToTop();
        }

        // Resolve the comparison partner when the menu opens, never retain an evicted photo.
        internal void FillHistoryMenu(ContextMenu menu,CaptureRecord shot)
        {
            menu.Items.Clear();
            if(!recent.Contains(shot)) return;
            var photo=shot.Picture;
            menu.Items.Add(Ui.Menu("继续编辑",()=>Edit(photo)));
            menu.Items.Add(Ui.Menu("另存为 PNG",()=>SaveRecent(photo)));
            if(recent.Count>1)
            {
                var other=recent[recent[0]==shot?1:0].Picture;
                if(Photos.Bounds(other)==Photos.Bounds(photo))
                    menu.Items.Add(Ui.Menu("与"+(other==recent[0].Picture?"最新一张":"上一张")+"对比",()=>CompareModal(photo,other)));
            }
            menu.Items.Add(new System.Windows.Controls.Separator());
            menu.Items.Add(Ui.Menu("移除这张记录",()=>RemoveRecent(photo),"Delete"));
        }

        void SetBackgroundStatus(bool ready,string key)
        {
            bool conflict=retryKeys.Visibility==Visibility.Visible;
            bool normal=ready && !conflict;
            string label=(!ready?"托盘重连中":conflict?"按键冲突":"后台运行")+"  ▾";
            string tip="拾帧 "+Program.Version+" · 本地处理 · "+key+(ready?" · 关闭主窗口后继续运行":" · 托盘暂不可用，保留任务栏入口");
            if(background.Text==label && tip.Equals(backgroundButton.ToolTip)) return;
            background.Text=label;
            background.Foreground=Ui.Paint(normal?"#007661":"#914907");
            backgroundButton.Background=Ui.Paint(normal?"#E2F8F2":"#FFF1D9");
            backgroundButton.ToolTip=tip;
            System.Windows.Automation.AutomationProperties.SetName(backgroundButton,
                background.Text+"，"+backgroundButton.ToolTip+"，点此查看或退出拾帧");
        }

        void BackgroundMenu()
        {
            var menu=new ContextMenu {PlacementTarget=backgroundButton,Placement=PlacementMode.Bottom};
            menu.Items.Add(Ui.Menu("截取屏幕",()=>BeginCapture(Job.Edit,0,true),keys[0].Text));
            menu.Items.Add(Ui.Menu("快捷键和隐私设置",Preferences));
            menu.Items.Add(new System.Windows.Controls.Separator());
            menu.Items.Add(Ui.Menu("收起并继续运行",ToTray,"Esc"));
            menu.Items.Add(Ui.Menu("退出拾帧",ExitApp));
            menu.IsOpen=true;
        }

        void ShowDelay()
        {
            var menu = new ContextMenu { PlacementTarget=delay, Placement=PlacementMode.Bottom };
            foreach (int time in new [] {1,3,5,10})
            {
                int t=time;
                var item = new MenuItem { Header= t+" 秒", IsChecked=t==seconds };
                item.Click += (s,e) => { seconds = t; delay.Text = t + " 秒  ▾"; };
                menu.Items.Add(item);
            }
            menu.IsOpen=true;
        }
    }
}
