using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shizhen
{
    internal sealed class ImageView : FrameworkElement
    {
        readonly BitmapSource before, after;
        double scale=1;
        Point center,anchor;
        bool panning;
        public bool Zoomed { get { return scale>1; } }
        public Action ViewChanged=delegate { };
        readonly bool preview;
        static readonly Brush transparency=Checkerboard();
        static Brush Checkerboard()
        {
            var tile=new DrawingGroup();
            using(var dc=tile.Open())
            {
                dc.DrawRectangle(Brushes.White,null,new Rect(0,0,20,20));
                dc.DrawRectangle(Ui.Line,null,new Rect(0,0,10,10));
                dc.DrawRectangle(Ui.Line,null,new Rect(10,10,10,10));
            }
            var brush=new DrawingBrush(tile) { TileMode=TileMode.Tile,
                ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,20,20) };
            brush.Freeze();
            return brush;
        }
        double Dpi
        {
            get
            {
                var host=PresentationSource.FromVisual(this);
                return host==null?1:host.CompositionTarget.TransformToDevice.M11;
            }
        }
        double FitScale
        {
            get
            {
                double fit=Math.Min(ActualWidth/before.PixelWidth,ActualHeight/before.PixelHeight);
                return preview?Math.Min(1/Dpi,fit):fit;
            }
        }
        public double PixelScale { get { return FitScale*scale*Dpi; } }
        public void ActualPixels()
        {
            if(FitScale>0) ZoomAt(new Point(ActualWidth/2,ActualHeight/2),1/(FitScale*Dpi));
        }
        internal Rect ImageArea
        {
            get
            {
                double k=FitScale*scale,w=before.PixelWidth*k,h=before.PixelHeight*k;
                double x=w<=ActualWidth?(ActualWidth-w)*.5:Layout.Clamp(ActualWidth*.5-k*center.X,ActualWidth-w,0);
                double y=h<=ActualHeight?(ActualHeight-h)*.5:Layout.Clamp(ActualHeight*.5-k*center.Y,ActualHeight-h,0);
                return new Rect(x,y,w,h);
            }
        }
        BitmapSource single;
        public bool ShowingSingle { get { return single!=null; } }
        List<Rect> regions;
        public int RegionCount { get { return regions==null?0:regions.Count; } }
        public int Region { get; private set; }
        public long ChangedPixels { get; private set; }
        public void ShowSingle(BitmapSource value,List<Rect> areas=null,long pixels=0)
        {
            single=value;
            regions=value==null?null:areas;
            Region=-1;
            ChangedPixels=pixels;
            Cursor=ShowingSingle?Cursors.Arrow:Cursors.SizeWE;
            ViewChanged(); InvalidateVisual();
        }

        public void Visit(int step)
        {
            if(RegionCount==0) return;
            Region=Region<0?(step<0?RegionCount-1:0):(Region+step+RegionCount)%RegionCount;
            Locate(regions[Region]);
        }

        public bool CanLocate
        {
            get { return RegionCount>1 || RegionCount==1 && Magnification(regions[0])>1; }
        }
        public double Ratio = .5;
        public Action<double> Changed = delegate { };

        public ImageView(BitmapSource image,List<Rect> areas) : this(image,image)
        {
            preview=true;
            ShowSingle(image,areas);
        }

        public ImageView(BitmapSource left, BitmapSource right)
        {
            before = left; after = right; Cursor = Cursors.SizeWE;
            ClipToBounds = true;
            Focusable = true;
            SizeChanged+=(s,e)=>{
                if(!ShowingSingle) return;
                if(Region>=0) Locate(regions[Region]);
                else ViewChanged();
            };
            MouseDown+=(s,e)=>{
                if(e.ChangedButton!=MouseButton.Left && e.ChangedButton!=MouseButton.Middle) return;
                Focus();
                if(e.ClickCount==2) { Reset(); return; }
                panning=ShowingSingle || e.ChangedButton==MouseButton.Middle;
                anchor=e.GetPosition(this);
                if(CaptureMouse() && !panning) Drag(anchor);
                if(panning) Cursor=Cursors.ScrollAll;
            };
            MouseMove+=(s,e)=>{
                if(!IsMouseCaptured) return;
                Point p=e.GetPosition(this);
                if(panning)
                {
                    var rect=ImageArea;
                    if(FitScale>0)
                    {
                        center=new Point((ActualWidth*.5-rect.X+anchor.X-p.X)/(FitScale*scale),
                            (ActualHeight*.5-rect.Y+anchor.Y-p.Y)/(FitScale*scale));
                        InvalidateVisual();
                    }
                    anchor=p;
                }
                else Drag(p);
            };
            MouseUp+=(s,e)=>{ if(IsMouseCaptured) ReleaseMouseCapture(); };
            LostMouseCapture+=(s,e)=>Cursor=ShowingSingle?Cursors.Arrow:Cursors.SizeWE;
            MouseWheel+=(s,e)=>{ ZoomAt(e.GetPosition(this),scale*(e.Delta>0?1.25:.8)); e.Handled=true; };
        }

        void Drag(Point point)
        {
            var rect=ImageArea;
            if(!ShowingSingle && rect.Width>0) Set((point.X-rect.Left)/rect.Width);
        }

        public void Reset() { scale=1; Region=-1; center=new Point(); ViewChanged(); InvalidateVisual(); }

        internal void ZoomAt(Point at,double next)
        {
            if(FitScale<=0) return;
            var rect=ImageArea;
            double old=scale;
            scale=Layout.Clamp(next,1,Math.Max(8,8/FitScale));
            if(!Zoomed) Region=-1;
            center=new Point(((at.X-rect.Left)/old+(ActualWidth*.5-at.X)/scale)/FitScale,
                ((at.Y-rect.Top)/old+(ActualHeight*.5-at.Y)/scale)/FitScale);
            ViewChanged(); InvalidateVisual();
        }

        double Magnification(Rect affected)
        {
            if(FitScale<=0) return 1;
            // Leave room for nearby labels when reviewing a mask.
            double context=preview?3:1;
            double target=Math.Min(ActualWidth/(affected.Width*context+32),ActualHeight/(affected.Height*context+32));
            return Math.Max(1,Math.Min(8,target)/FitScale);
        }

        public void Locate(Rect affected)
        {
            if(affected.IsEmpty || FitScale<=0) return;
            center=new Point(affected.X+affected.Width*.5,affected.Y+affected.Height*.5);
            scale=Magnification(affected);
            ViewChanged(); InvalidateVisual();
        }

        public void Set(double value)
        {
            Ratio = Layout.Clamp(value,0,1);
            Changed(Ratio); InvalidateVisual();
        }

        void Paint(DrawingContext dc, Rect box, double divider)
        {
            dc.DrawRectangle(Brushes.White, null, box);
            dc.DrawImage(before, box);
            dc.PushClip(new RectangleGeometry(new Rect(divider, box.Top, Math.Max(0,box.Right-divider), box.Height)));
            dc.DrawRectangle(Brushes.White, null, box);
            dc.DrawImage(after,box);
            dc.Pop();
        }

        public BitmapSource Output()
        {
            if (ShowingSingle) return single;
            return Photos.Render(before.PixelWidth,before.PixelHeight,
                dc => Paint(dc, Photos.Bounds(before), Math.Round(Ratio * before.PixelWidth)));
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Ui.Dark,null,new Rect(RenderSize));
            var imageArea=ImageArea;
            if(imageArea.Width<=0 || imageArea.Height<=0) return;
            if (ShowingSingle)
            {
                if(preview && single.Format!=PixelFormats.Bgr32) dc.DrawRectangle(transparency,null,imageArea);
                dc.DrawImage(single,imageArea);
                return;
            }
            double divider = imageArea.X + imageArea.Width * Ratio;
            Paint(dc, imageArea,divider);
            dc.DrawLine(new Pen(Ui.White,2), new Point(divider,imageArea.Y),new Point(divider,imageArea.Bottom));
            var p = new Point(divider, ActualHeight / 2);
            dc.DrawEllipse(Ui.Accent,new Pen(Ui.White,2),p,18,18);
            foreach (int side in new[] {-1,1})
            {
                Point tip = p + new Vector(9 * side,0);
                dc.DrawLine(new Pen(Ui.White,2), tip,p + new Vector(4 * side,-5));
                dc.DrawLine(new Pen(Ui.White,2), tip,p + new Vector(4 * side, 5));
            }
        }
    }

    internal sealed class CompareWindow : Window
    {
        public Action<BitmapSource> Remember = delegate { };
        internal readonly ImageView View;
        public CompareWindow(BitmapSource first, BitmapSource second, bool covered=false)
        {
            if (first.PixelWidth != second.PixelWidth || first.PixelHeight != second.PixelHeight)
                throw new ArgumentException("对比需要相同的像素尺寸，以免缩放掩盖差异。可改用横向拼图。");
            Title = "拾帧 · 前后对比";
            Width = Math.Min(1072,SystemParameters.WorkArea.Width);
            Height = Math.Min(720,SystemParameters.WorkArea.Height);
            MinWidth = 620; MinHeight = 320;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Ui.Dark;
            var panel = new DockPanel { Background = Ui.Dark };
            var measure = Ui.Label("50%",13,Ui.Quiet);
            measure.Width = 52;
            var view = View = new ImageView(first,second);
            view.Changed = ratio => measure.Text = Math.Round(ratio*100) + "%";
            string message=covered?"已沿用原图遮挡位置，内容移动后请检查新图。":"拖动分隔线  ·  滚轮缩放  ·  中键平移  ·  双击还原  ·  导出完整图片";
            var tip=Ui.Label(message,12,Ui.Quiet);
            var center=Ui.Command("compare","回到中线和全图",()=>{ view.Reset(); view.Set(.5); },"居中");
            var title=Ui.Label("左侧 原图    /    右侧 新图",15,Ui.White,true);
            BitmapSource changes=null;
            long changed=0;
            var regions=new List<Rect>();
            var index=Ui.Label("",13,Ui.White,true);
            index.MinWidth=70; index.TextAlignment=TextAlignment.Center;
            var nav=Ui.Row(Ui.Command("previous","上一处变化  ←",()=>view.Visit(-1)),index,
                Ui.Command("next","下一处变化  →",()=>view.Visit(1)));
            nav.Margin=new Thickness(14,0,0,0);
            nav.Visibility=Visibility.Collapsed;
            bool closed=false;
            Closed+=(s,e)=>closed=true;
            var locate=Ui.Command("fit","定位变化区域  F",()=>{
                if(view.Zoomed) view.Reset(); else view.Visit(1);
            },"定位",Ui.White,Ui.Accent);
            locate.Visibility=Visibility.Collapsed;
            view.ViewChanged=()=>{
                locate.Visibility=view.Zoomed || view.CanLocate ? Visibility.Visible : Visibility.Collapsed;
                nav.Visibility=view.RegionCount>1?Visibility.Visible:Visibility.Collapsed;
                index.Text=view.Region<0?view.RegionCount+" 处":(view.Region+1)+" / "+view.RegionCount;
                ((TextBlock)((StackPanel)locate.Content).Children[1]).Text=view.Zoomed?"全图":"定位";
                locate.ToolTip=view.Zoomed?"恢复全图  F":"定位变化区域  F";
                System.Windows.Automation.AutomationProperties.SetName(locate,(string)locate.ToolTip);
            };
            var save=Ui.Command("save","保存完整对比图  Ctrl+S",()=>{
                try { var photo=view.Output(); if(Local.Save(this,photo)) Remember(photo); }
                catch(Exception ex) { Local.Error(this,ex); }
            },"保存");
            var copy=Ui.Command("copy","复制完整对比图  Ctrl+C",()=>{
                try { var photo=view.Output(); Local.Copy(photo); Remember(photo); Close(); }
                catch(Exception ex) { Local.Error(this,ex); }
            },"复制",Ui.White,Ui.Accent);
            var diff=Ui.Command("eye","突出变化区域或回到滑动对比  D",delegate{},"差异",Ui.White,Ui.Paint("#464C67"));
            var switchLabel=(TextBlock)((StackPanel)diff.Content).Children[1];
            view.ViewChanged+=()=>{
                bool show=view.ShowingSingle;
                center.Visibility=measure.Visibility=show?Visibility.Collapsed:Visibility.Visible;
                switchLabel.Text=show?"滑动":"差异";
                title.Text=!show?"左侧 原图    /    右侧 新图":view.ChangedPixels==0?"没有超过阈值的变化":
                    "变化 "+view.ChangedPixels.ToString("N0")+" 像素    ·    "+
                    ((double)view.ChangedPixels/(first.PixelWidth*first.PixelHeight)).ToString("P2");
                string navigate=view.RegionCount>1?"← → 逐处查看  ·  ":view.CanLocate?"F 定位  ·  ":"";
                tip.Text=show?navigate+"颜色差超过 8 的像素标红  ·  滚轮缩放  ·  导出完整差异图"+(covered?"  ·  请复核遮挡":""):message;
            };
            diff.Click+=async(s,e)=>{
                if (!diff.IsEnabled) return;
                diff.IsEnabled=save.IsEnabled=copy.IsEnabled=false;
                try
                {
                    bool show=!view.ShowingSingle;
                    if (show && changes==null)
                    {
                        tip.Text="正在逐像素比对两张图片…";
                        Rect affected;
                        changes=await Task.Run(()=>Photos.Difference(first,second,out changed,out affected,regions));
                        if(closed) return;
                    }
                    view.ShowSingle(show?changes:null,regions,changed);
                }
                catch(Exception ex) { if(!closed) { tip.Text=message; Local.Error(this,ex); } }
                finally { diff.IsEnabled=save.IsEnabled=copy.IsEnabled=true; }
            };
            var actions = Ui.Row(measure,center,locate,diff,save,copy);
            var header = new DockPanel { Margin = new Thickness(18,12,18,12) };
            DockPanel.SetDock(actions,Dock.Right);
            header.Children.Add(actions);
            header.Children.Add(title);
            DockPanel.SetDock(header,Dock.Top);
            panel.Children.Add(header);
            tip.TextAlignment=TextAlignment.Center; tip.Margin=new Thickness(12);
            tip.TextWrapping=TextWrapping.Wrap;
            var footer=new DockPanel { MinHeight=46 };
            footer.Children.Add(nav);
            footer.Children.Add(tip);
            DockPanel.SetDock(footer,Dock.Bottom);
            panel.Children.Add(footer);
            panel.Children.Add(view);
            Content = panel;
            PreviewKeyDown += (s,e) => {
                if(e.Key==Key.Escape) { Close(); return; }
                if(Keyboard.Modifiers==ModifierKeys.Control)
                {
                    if(e.Key==Key.D0) { view.Reset(); e.Handled=true; }
                    var action=e.Key==Key.C?copy:e.Key==Key.S?save:null;
                    if(action!=null && action.IsEnabled && !e.IsRepeat)
                    { action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); e.Handled=true; }
                    return;
                }
                if(e.Key==Key.F && !e.IsRepeat && locate.Visibility==Visibility.Visible)
                { locate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); e.Handled=true; }
                if (e.Key==Key.D && diff.IsEnabled && !e.IsRepeat)
                { diff.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); e.Handled=true; }
                if (view.ShowingSingle)
                {
                    if(e.Key==Key.Left || e.Key==Key.Right)
                    { view.Visit(e.Key==Key.Left?-1:1); e.Handled=true; }
                    return;
                }
                if (e.Key == Key.Left) view.Set(view.Ratio - .01);
                else if (e.Key == Key.Right) view.Set(view.Ratio + .01);
                else if (e.Key == Key.Home) view.Set(0);
                else if (e.Key == Key.End) view.Set(1);
                else return;
                e.Handled=true;
            };
        }
    }
}
