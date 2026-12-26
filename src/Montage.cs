using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shizhen
{
    internal sealed class MontageWindow : Window
    {
        public BitmapSource Result;
        public Func<string[]> AddFiles;
        readonly List<BitmapSource> sources;
        readonly ListBox order = new ListBox { BorderThickness=new Thickness(0),Padding=new Thickness(5) };
        readonly ComboBox direction, spacing;
        readonly MontagePreview preview;
        readonly TextBlock count = Ui.Label("",13,Ui.Muted);
        readonly Button go, compare;
        public Action<BitmapSource> Remember=delegate { };
        int Gap { get { return new[] {0,8,16,32}[spacing.SelectedIndex]; } }

        public MontageWindow(List<BitmapSource> items,bool horizontal)
        {
            Title="拾帧 · 拼图";
            sources=items;
            FontFamily=Ui.Face;
            Width=Math.Min(880,SystemParameters.WorkArea.Width); Height=Math.Min(620,SystemParameters.WorkArea.Height);
            MinWidth=600; MinHeight=375; WindowStartupLocation=WindowStartupLocation.CenterOwner;
            Background=Ui.White;
            var panel=new DockPanel { LastChildFill=true, Background=Ui.White, Margin=new Thickness(16) };
            Content=panel;
            direction=new ComboBox { ItemsSource=new [] {"横向","纵向"}, SelectedIndex=horizontal?0:1, Padding=new Thickness(6),Width=76 };
            spacing=new ComboBox { ItemsSource=new [] {"无间距","8 px","16 px","32 px"}, SelectedIndex=0,Padding=new Thickness(6),Width=84 };
            go=Ui.Command("accept","合成并在编辑器中打开",Generate,"进入编辑",Ui.White,Ui.Accent);
            var header=new DockPanel { Margin=new Thickness(0,0,0,16) };
            DockPanel.SetDock(go,Dock.Right); header.Children.Add(go);
            compare=Ui.Command("compare","用分隔线对比两张同尺寸图片",Compare,"滑动对比",Ui.Accent,Ui.Soft);
            compare.Margin=new Thickness(0,1,8,1);
            DockPanel.SetDock(compare,Dock.Right); header.Children.Add(compare);
            var settings=Ui.Row(direction, Ui.Label("   间距  ",13,Ui.Muted),spacing);
            settings.Margin=new Thickness(0,0,12,0);
            header.Children.Add(settings); header.Children.Add(count);
            DockPanel.SetDock(header,Dock.Top); panel.Children.Add(header);
            var rack=new DockPanel { Width=188,Margin=new Thickness(0,0,12,0) };
            var actions=Ui.Row(Ui.Command("plus","添加图片",AddImages,"",Ui.Ink),
                Ui.Command("arrow","将图片上移",()=>MoveItem(-1),"",Ui.Ink),
                Ui.Command("arrow","将图片下移",()=>MoveItem(1),"",Ui.Ink),
                Ui.Command("trash","从拼图中移除",Remove,"",Ui.Ink));
            for(int i=1;i<=2;i++)
            {
                var button=(Button)actions.Children[i];
                var icon=(FrameworkElement)button.Content;
                icon.RenderTransformOrigin=new Point(.5,.5);
                icon.RenderTransform=new RotateTransform(i==1?-45:135);
            }
            DockPanel.SetDock(actions,Dock.Bottom); rack.Children.Add(actions);
            rack.Children.Add(order);
            DockPanel.SetDock(rack,Dock.Left); panel.Children.Add(rack);
            preview=new MontagePreview(items);
            panel.Children.Add(preview);
            direction.SelectionChanged += (s,e)=>RefreshPreview();
            spacing.SelectionChanged += (s,e)=>RefreshPreview();
            order.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Delete) { Remove(); e.Handled=true; }
                if(Keyboard.Modifiers==ModifierKeys.Control && (e.Key==Key.Up || e.Key==Key.Down))
                { MoveItem(e.Key==Key.Up?-1:1); e.Handled=true; }
            };
            PreviewKeyDown += (s,e)=>{ if(e.Key==Key.Escape) Close(); };
            Rebuild(0);
        }

        void Rebuild(int select)
        {
            order.Items.Clear();
            for (int i=0;i<sources.Count;i++)
            {
                var source=sources[i];
                var img = new Image { Source=source, Width=57, Height=48, Margin=new Thickness(0,0,7,0) };
                order.Items.Add(Ui.Row(img,Ui.Label((i+1).ToString("00")+"\n"+source.PixelWidth+" × "+source.PixelHeight,12,Ui.Ink)));
            }
            order.SelectedIndex=Math.Max(0,Math.Min(sources.Count-1,select));
            if (order.SelectedItem!=null) order.ScrollIntoView(order.SelectedItem);
            RefreshPreview();
        }

        void RefreshPreview()
        {
            bool across=direction.SelectedIndex==0;
            int extra=Gap*(sources.Count-1);
            int w=across?sources.Sum(i=>i.PixelWidth)+extra:sources.Max(i=>i.PixelWidth);
            int h=across?sources.Max(i=>i.PixelHeight):sources.Sum(i=>i.PixelHeight)+extra;
            bool valid=Photos.CanFit(w,h);
            count.Text=(valid?sources.Count+" 张":"尺寸超限")+"    "+w+" × "+h+" px";
            count.Foreground=valid?Ui.Muted:Ui.Paint("#BA3833");
            preview.ShowPlan(across,Gap,w,h);
            count.ToolTip=count.Text;
            go.IsEnabled=valid && sources.Count>=2;
            ToolTipService.SetShowOnDisabled(go,true);
            go.ToolTip=!valid?"请切换方向、减少间距或移除部分图片":sources.Count<2?"请先添加另一张图片":"合成并在编辑器中打开";
            compare.Visibility=sources.Count==2?Visibility.Visible:Visibility.Collapsed;
            compare.IsEnabled=CanCompare(sources);
            ToolTipService.SetShowOnDisabled(compare,true);
            compare.ToolTip=compare.IsEnabled ? "拖动分隔线对比两张图片" : "像素尺寸不同，请先裁成相同大小";
        }

        internal static bool CanCompare(IList<BitmapSource> images)
        {
            return images.Count==2 && Photos.Bounds(images[0])==Photos.Bounds(images[1]);
        }

        void Compare()
        {
            if (!CanCompare(sources)) return;
            new CompareWindow(sources[0],sources[1]) { Owner=this, Remember=Remember }.ShowDialog();
        }

        void AddImages()
        {
            string[] paths=AddFiles();
            if (paths==null || paths.Length==0) return;
            try
            {
                sources.AddRange(Photos.OpenMany(paths,sources));
                Rebuild(sources.Count-1);
            }
            catch (Exception ex) { Local.Error(this,ex); }
        }

        void Remove()
        {
            int i=order.SelectedIndex;
            if (i<0 || sources.Count<=1) return;
            sources.RemoveAt(i); Rebuild(i);
        }

        void MoveItem(int delta)
        {
            int from=order.SelectedIndex,to=from+delta;
            if (from<0 || to<0 || to>=sources.Count) return;
            var item=sources[from]; sources.RemoveAt(from); sources.Insert(to,item); Rebuild(to);
        }

        void Generate()
        {
            try { Result=Photos.Stitch(sources,direction.SelectedIndex==0,Gap); Close(); }
            catch (Exception ex) { Local.Error(this,ex); }
        }
    }

    internal sealed class MontagePreview : FrameworkElement
    {
        readonly IList<BitmapSource> items;
        int w,h,gap;
        bool across;
        public MontagePreview(IList<BitmapSource> images) { items=images; }
        public void ShowPlan(bool horizontal,int spacing,int width,int height)
        {
            across=horizontal; gap=spacing; w=width; h=height; InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(Ui.Paper,null,new Rect(RenderSize),10,10);
            if (w<1 || h<1 || ActualWidth<=32 || ActualHeight<=32) return;
            double scale=Math.Min((ActualWidth-32)/w,(ActualHeight-32)/h);
            dc.PushTransform(new TranslateTransform((ActualWidth-w*scale)/2,(ActualHeight-h*scale)/2));
            dc.PushTransform(new ScaleTransform(scale,scale));
            Photos.PaintMontage(dc,items,across,gap,w,h);
            dc.Pop(); dc.Pop();
        }
    }
}
