using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shizhen
{
    internal sealed class Pin : Window
    {
        readonly BitmapSource original;
        readonly Image image;
        readonly Popup popup=new Popup { AllowsTransparency=true,Placement=PlacementMode.Custom,StaysOpen=true };
        readonly DispatcherTimer dismiss=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(240) };
        readonly TextBlock zoomLabel=Ui.Label("",12,Ui.White,true), alphaLabel=Ui.Label("",12,Ui.White,true);
        readonly Slider alpha=new Slider {Minimum=15,Maximum=100,Value=100,Width=84,IsMoveToPointEnabled=true,
            SmallChange=1,LargeChange=5,VerticalAlignment=VerticalAlignment.Center};
        readonly Button keep;
        internal readonly Border Toolbar;
        double normalOpacity=1;
        bool passing,panning;
        Point start;
        Vector pan;
        public Action Edit=delegate { };
        public Action NotifyPass=delegate { };
        internal double Level { get; private set; }
        internal Vector Offset { get; private set; }

        public Pin(BitmapSource photo)
        {
            original=photo;
            Title="拾帧 · 贴图";
            WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true; Background=Brushes.Transparent; ShowInTaskbar=false; Topmost=true;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            var canvas=new Canvas { Background=Ui.Paint("#01000000"),ClipToBounds=true };
            image=new Image { Source=photo,Stretch=Stretch.Fill,IsHitTestVisible=false };
            canvas.Children.Add(image); Content=canvas;
            keep=Ui.Command("pin","切换置顶  T",ToggleTop,"",Ui.White,Ui.Accent);
            var reset=Ui.Button("恢复原始像素  双击 / Ctrl+1",zoomLabel,ActualPixels);
            reset.Width=54; reset.Height=32;
            var opaque=Ui.Button("恢复完全不透明",alphaLabel,()=>SetOpacity(1));
            opaque.Width=43; opaque.Height=32;
            alpha.Foreground=Ui.Paint("#A6A0FF"); alpha.Background=Ui.Paint("#565E7A");
            alpha.ToolTip="不透明度  Ctrl+滚轮";
            System.Windows.Automation.AutomationProperties.SetName(alpha,"贴图不透明度");
            alpha.ValueChanged+=(s,e)=>SetOpacity(e.NewValue/100);
            var controls=Ui.Row(
                Ui.Command("minus","缩小  −",()=>ScaleBy(-1)),reset,
                Ui.Command("plus","放大  +",()=>ScaleBy(1)),Ui.Command("fit","适合屏幕  F",Fit),
                Ui.Rule(),Ui.Icon("eye",Ui.Quiet,17),alpha,opaque,Ui.Rule(),keep,
                Ui.Command("pen","重新编辑  E",()=>Edit()),
                Ui.Command("copy","复制原图  Ctrl+C",Copy),
                Ui.Command("save","保存原图  Ctrl+S",Save),
                Ui.Command("pointer","鼠标穿透  X   在主界面或托盘恢复",()=>Pass(true)),
                Ui.Command("close","关闭贴图  Esc",Close));
            Toolbar=Ui.Box(Ui.Dark,10,controls,4);
            Toolbar.BorderBrush=Ui.Paint("#505469"); Toolbar.BorderThickness=new Thickness(1);
            popup.PlacementTarget=canvas;
            popup.CustomPopupPlacementCallback=Placements;
            var menu=new ContextMenu();
            menu.Items.Add(Ui.Menu("编辑图片",()=>Edit(),"E"));
            menu.Items.Add(Ui.Menu("复制原图",Copy,"Ctrl+C"));
            menu.Items.Add(Ui.Menu("保存 PNG",Save,"Ctrl+S"));
            menu.Items.Add(new Separator());
            menu.Items.Add(Ui.Menu("恢复原始像素",ActualPixels,"双击"));
            menu.Items.Add(Ui.Menu("适合屏幕",Fit,"F"));
            menu.Items.Add(Ui.Menu("恢复完全不透明",()=>SetOpacity(1),"Ctrl+滚轮"));
            menu.Items.Add(Ui.Menu("切换置顶",ToggleTop,"T"));
            menu.Items.Add(Ui.Menu("开启穿透，可在托盘恢复",()=>Pass(true),"X"));
            menu.Items.Add(Ui.Menu("关闭贴图",Close,"Esc"));
            ContextMenu=menu;
            menu.Opened+=(s,e)=>Dismiss();
            menu.Closed+=(s,e)=>Hover();
            dismiss.Tick+=(s,e)=>{ dismiss.Stop(); Hover(); };
            MouseEnter+=(s,e)=>Hover(); Toolbar.MouseEnter+=(s,e)=>dismiss.Stop();
            MouseLeave+=(s,e)=>dismiss.Start(); Toolbar.MouseLeave+=(s,e)=>dismiss.Start();
            IsVisibleChanged+=(s,e)=>{ if(!IsVisible) Dismiss(); };
            Closed+=(s,e)=>{ Dismiss(); popup.Child=null; };
            SourceInitialized+=(s,e)=>Fit();
            DpiChanged+=(s,e)=>{ if(!passing) ZoomAt(Center,Level); };
            MouseDown+=Down;
            MouseMove+=(s,e)=>{ if(panning) Pan(pan+(e.GetPosition(this)-start)); };
            MouseUp+=(s,e)=>{ if(panning && e.ChangedButton==MouseButton.Middle) ReleaseMouseCapture(); };
            LostMouseCapture+=(s,e)=>{ panning=false; Cursor=Cursors.Arrow; Hover(); };
            MouseWheel+=(s,e)=>{
                int step=Math.Sign(e.Delta);
                if((Keyboard.Modifiers&ModifierKeys.Control)!=0) SetOpacity(Opacity+step*.05);
                else if((Keyboard.Modifiers&ModifierKeys.Shift)!=0) Pan(Offset+new Vector(0,step*64));
                else ScaleBy(step,e.GetPosition(this),(Keyboard.Modifiers&ModifierKeys.Alt)!=0);
                e.Handled=true;
            };
            KeyDown+=KeyPressed;
            SetOpacity(1);
            Fit();
        }

        void ToggleTop() { Topmost=!Topmost; keep.Background=Topmost?Ui.Accent:Brushes.Transparent; }

        // Keep controls outside the picture, including for very small pins.
        internal static CustomPopupPlacement[] Placements(Size bar,Size picture,Point offset)
        {
            double x=(picture.Width-bar.Width)/2;
            return new[]{
                new CustomPopupPlacement(new Point(x,picture.Height),PopupPrimaryAxis.Horizontal),
                new CustomPopupPlacement(new Point(x,-bar.Height),PopupPrimaryAxis.Horizontal)
            };
        }

        void Dismiss() { dismiss.Stop(); popup.IsOpen=false; }

        void Hover()
        {
            dismiss.Stop();
            if(!IsVisible || passing || panning || ContextMenu.IsOpen || (!IsMouseOver && !Toolbar.IsMouseOver))
            { Dismiss(); return; }
            keep.Background=Topmost?Ui.Accent:Brushes.Transparent;
            SetOpacity(Opacity);
            if(popup.Child==null) popup.Child=Toolbar;
            popup.IsOpen=true;
        }

        void Down(object sender,MouseButtonEventArgs e)
        {
            if(e.ChangedButton==MouseButton.Middle)
            {
                Dismiss(); start=e.GetPosition(this); pan=Offset;
                panning=CaptureMouse();
                if(panning) Cursor=Cursors.ScrollAll;
                e.Handled=true;
            }
            if(e.ChangedButton!=MouseButton.Left) return;
            if(e.ClickCount==2) { ActualPixels(); return; }
            if(e.LeftButton!=MouseButtonState.Pressed) return;
            Dismiss();
            try { DragMove(); }
            finally { Hover(); }
        }

        void KeyPressed(object sender,KeyEventArgs e)
        {
            if(e.Key==Key.Escape) { if(passing) Pass(false); else Close(); return; }
            if(e.Key==Key.X && Keyboard.Modifiers==ModifierKeys.None) { Pass(!passing); return; }
            if(Keyboard.Modifiers==ModifierKeys.Control)
            {
                if(e.Key==Key.C) Copy();
                if(e.Key==Key.S) Save();
                if(e.Key==Key.D1 || e.Key==Key.NumPad1) ActualPixels();
                if(e.Key==Key.D0 || e.Key==Key.NumPad0) Fit();
            }
            if(Keyboard.Modifiers!=ModifierKeys.None || passing) return;
            switch(e.Key)
            {
                case Key.T: ToggleTop(); break;
                case Key.E: Edit(); break;
                case Key.F: Fit(); break;
                case Key.Add: case Key.OemPlus: ScaleBy(1); break;
                case Key.Subtract: case Key.OemMinus: ScaleBy(-1); break;
                case Key.Down: Pan(Offset+new Vector(0,-64)); break;
                case Key.Up: Pan(Offset+new Vector(0,64)); break;
                case Key.Left: Pan(Offset+new Vector(64,0)); break;
                case Key.Right: Pan(Offset+new Vector(-64,0)); break;
            }
        }

        double Dpi
        {
            get
            {
                var source=PresentationSource.FromVisual(this);
                return source==null?1:source.CompositionTarget.TransformToDevice.M11;
            }
        }
        Point Center { get { return new Point(Width/2,Height/2); } }

        void ActualPixels() { ZoomAt(Center,1); }

        // WorkArea alone always describes the primary monitor. A pin may be dragged anywhere.
        Size WorkPixels
        {
            get
            {
                var host=PresentationSource.FromVisual(this) as System.Windows.Interop.HwndSource;
                if(host==null) return SystemParameters.WorkArea.Size;
                var area=System.Windows.Forms.Screen.FromHandle(host.Handle).WorkingArea;
                return new Size(area.Width,area.Height);
            }
        }

        internal void Fit() { ResizeAt(Level>0?Center:new Point(),null,WorkPixels,Dpi); }

        void ScaleBy(int step) { ScaleBy(step,Center,false); }

        internal void ScaleBy(int step,Point at,bool fine)
        {
            double next=Level*Math.Pow(fine?1.01:1.12,step);
            if((Level-1)*(next-1)<0) next=1;
            ZoomAt(at,next);
        }

        internal void ZoomAt(Point point,double target)
        {
            ResizeAt(point,target,WorkPixels,Dpi);
        }

        internal void ResizeAt(Point point,double? target,Size workPixels,double dpi)
        {
            double before=image.Width;
            double fit=Math.Min(workPixels.Width/original.PixelWidth,workPixels.Height/original.PixelHeight);
            Level=target.HasValue?Layout.Clamp(target.Value,Math.Min(.02,fit*.5),16):Math.Min(1,fit*.74);
            image.Width=original.PixelWidth*Level/dpi;
            image.Height=original.PixelHeight*Level/dpi;
            double w=Math.Min(workPixels.Width/dpi,Math.Max(24,image.Width));
            double h=Math.Min(workPixels.Height/dpi,Math.Max(24,image.Height));
            Vector move=new Vector();
            if(before>0)
            {
                var after=new Point(point.X*w/Width,point.Y*h/Height);
                move=(Vector)after-((Vector)point-Offset)*(image.Width/before);
                if(!Double.IsNaN(Left)) Left+=point.X-after.X;
                if(!Double.IsNaN(Top)) Top+=point.Y-after.Y;
            }
            Width=w; Height=h;
            Pan(move);
            zoomLabel.Text=Math.Round(Level*100,Level<.1?1:0)+"%";
        }

        internal void Pan(Vector position)
        {
            double x=Width-image.Width,y=Height-image.Height;
            Offset=new Vector(x>=0?x/2:Layout.Clamp(position.X,x,0),y>=0?y/2:Layout.Clamp(position.Y,y,0));
            Canvas.SetLeft(image,Offset.X); Canvas.SetTop(image,Offset.Y);
        }

        internal void SetOpacity(double value)
        {
            double percent=Math.Round(Layout.Clamp(value,.15,1)*100);
            Opacity=percent/100;
            alpha.Value=percent; alphaLabel.Text=percent+"%";
        }

        public void Align(Rect pixels)
        {
            Level=1;
            Width=image.Width=pixels.Width/Dpi;
            Height=image.Height=pixels.Height/Dpi;
            Pan(new Vector());
            zoomLabel.Text="100%";
            Local.Place(this,pixels);
            Pass(true);
        }

        void Save()
        {
            Dismiss();
            try { Local.Save(this,original); } catch(Exception ex) { Local.Error(this,ex); }
        }

        void Copy()
        {
            try { Local.Copy(original); } catch(Exception ex) { Local.Error(this,ex); }
        }

        public void Pass(bool on)
        {
            if(on==passing) return;
            try { Local.PassThrough(this,on); }
            catch(System.ComponentModel.Win32Exception ex) { Local.Error(this,ex); return; }
            passing=on;
            if(on)
            {
                Dismiss();
                normalOpacity=Opacity;
                Opacity=Math.Min(Opacity,.5);
                NotifyPass();
            }
            else { SetOpacity(normalOpacity); Hover(); }
        }
    }
}
