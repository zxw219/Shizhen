using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Shizhen
{
    internal sealed class FrameDialog : Window
    {
        readonly TextBox w=new TextBox(), h=new TextBox();
        readonly TextBlock error=Ui.Label("",12,Ui.Paint("#B93332"));
        readonly Rect area, start;
        public Rect Value;

        public FrameDialog(Rect full,Rect selection)
        {
            area=full;
            start=selection.IsEmpty?area:selection;
            Title="调整选区";
            FontFamily=Ui.Face;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            SizeToContent=SizeToContent.WidthAndHeight; ResizeMode=ResizeMode.NoResize;
            Background=Ui.White;
            var panel = new StackPanel { Margin=new Thickness(22) };
            panel.Children.Add(Ui.Label("选区尺寸",18,Ui.Ink,true));
            foreach(var box in new[]{w,h})
            {
                box.Width=114; box.FontSize=16; box.Padding=new Thickness(7);
                box.Margin=new Thickness(0,14,0,14); box.MaxLength=6;
                box.BorderBrush=Ui.Line;
            }
            System.Windows.Automation.AutomationProperties.SetName(w,"宽度");
            System.Windows.Automation.AutomationProperties.SetName(h,"高度");
            panel.Children.Add(Ui.Row(w,Ui.Label("   ×   ",16,Ui.Muted),h,Ui.Label("   px",13,Ui.Muted)));
            panel.Children.Add(Ui.Row(Preset(1,1),Preset(4,3),Preset(16,9),Preset(9,16)));
            panel.Children.Add(error);
            error.Height=32;
            var ok=Ui.Command("accept","应用尺寸",Apply,"应用尺寸",Ui.White,Ui.Accent);
            ok.IsDefault=true;
            panel.Children.Add(ok);
            Content=panel;
            SetSize(start.Width,start.Height);
            Loaded+=(s,e)=>{w.Focus();w.SelectAll();};
            PreviewKeyDown+=(s,e)=>{ if(e.Key==System.Windows.Input.Key.Escape) Close(); };
        }

        Button Preset(int x,int y)
        {
            var label=x+" : "+y;
            var b=Ui.Button(label,Ui.Label(label,13,Ui.Accent,true),() => {
                int k=(int)Math.Max(1,Math.Floor(Math.Min(start.Width/x,start.Height/y)));
                SetSize(x*k,y*k);
            },Ui.Soft);
            b.Width=70; b.Height=32; return b;
        }

        void SetSize(double width,double height)
        {
            w.Text=width.ToString("0"); h.Text=height.ToString("0");
        }

        void Apply()
        {
            int width,height;
            if (!Int32.TryParse(w.Text,out width) || !Int32.TryParse(h.Text,out height) ||
                width<1 || height<1 || width>area.Width || height>area.Height)
            {
                error.Text="请输入正整数，上限为 "+area.Width+" × "+area.Height+"。";
                return;
            }
            double x=Layout.Clamp(Math.Round(start.X+(start.Width-width)/2),0,area.Width-width);
            double y=Layout.Clamp(Math.Round(start.Y+(start.Height-height)/2),0,area.Height-height);
            Value=new Rect(x,y,width,height);
            DialogResult=true;
        }
    }
}
