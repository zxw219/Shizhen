using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Shizhen
{
    internal static class Ui
    {
        public static readonly FontFamily Face = new FontFamily("Microsoft YaHei UI, Segoe UI");
        public static readonly Brush Paper = Paint("#F6F7FB"), Ink = Paint("#171B31"), Muted = Paint("#606A80"),
            Accent = Paint("#5041DE"), Soft = Paint("#ECEBFF"), Line = Paint("#E1E3ED"),
            Dark = Paint("#202335"), Quiet = Paint("#CBD0E1"), White = Brushes.White;
        public static SolidColorBrush Paint(string hex)
        {
            var color = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            color.Freeze();
            return color;
        }

        static readonly string[] Palette={ "#F14645", "#FFAD1B", "#20CB8C", "#2493FF", "#8758FA", "#FFFFFF", "#151729" };

        public static void PaletteRow(Board board,StackPanel row,bool compact=false)
        {
            var colors=Row();
            var sizes=Row(Rule());
            var selected=Label("",12,Quiet,true);
            selected.Width=compact?40:56;
            selected.TextAlignment=TextAlignment.Center;
            var swatches=new Dictionary<Color,Ellipse>();
            var widths=new Dictionary<int,Button>();
            foreach(var hex in Palette)
            {
                var brush=Paint(hex);
                var circle=new Ellipse { Fill=brush,Stroke=Quiet,Width=17,Height=17 };
                var b=Button("颜色 "+hex,circle,()=>{ board.SetStyle(brush.Color,board.Weight); if(board.Focusable) board.Focus(); });
                b.Width=28; b.Height=30;
                if(compact) b.Margin=new Thickness(0,1,0,1);
                swatches.Add(brush.Color,circle);
                colors.Children.Add(b);
            }
            foreach(int px in new[]{2,4,7,11})
            {
                int value=px;
                var dot=new Ellipse { Width=px+1,Height=px+1,Fill=White };
                var b=Button(px+" px",dot,()=>{ board.SetStyle(board.Color,value); if(board.Focusable) board.Focus(); });
                b.Width=compact?28:30; b.Height=30;
                if(compact) b.Margin=new Thickness(0,1,0,1);
                widths.Add(px,b); sizes.Children.Add(b);
            }
            sizes.Children.Add(selected);
            row.Children.Add(colors); row.Children.Add(sizes);
            Action refresh=()=>{
                if(board.Busy) return;
                Tool mode=board.StyledTool;
                bool color=mode!=Tool.Mosaic && mode!=Tool.Cover && mode!=Tool.Eraser;
                colors.IsEnabled=color; sizes.IsEnabled=board.HasWidth;
                colors.Visibility=color || compact?Visibility.Visible:Visibility.Collapsed;
                sizes.Visibility=board.HasWidth || compact?Visibility.Visible:Visibility.Collapsed;
                foreach(var pair in swatches) pair.Value.StrokeThickness=pair.Key==board.Color?3:.5;
                foreach(var pair in widths)
                {
                    pair.Value.Background=pair.Key==board.Weight?Accent:Brushes.Transparent;
                    string name=SizeLabel(mode,pair.Key)+"    [ / ] 微调";
                    pair.Value.ToolTip=name;
                    AutomationProperties.SetName(pair.Value,name);
                }
                selected.Text=board.HasWidth?SizeLabel(mode,board.Weight):"";
            };
            board.Changed+=refresh;
            refresh();
        }

        static string SizeLabel(Tool mode,double weight)
        {
            return (mode==Tool.Mosaic?weight*3:mode==Tool.Text?14+weight*2:weight)+" px";
        }

        static readonly IDictionary<string, string> Lines = new Dictionary<string, string> {
            {"grip","M9,5 H9.5 M15,5 H15.5 M9,12 H9.5 M15,12 H15.5 M9,19 H9.5 M15,19 H15.5"},
            {"previous","M15,5 L8,12 L15,19"}, {"next","M9,5 L16,12 L9,19"},
            {"spotlight","M3,9 V5 H8 M16,5 H21 V9 M21,15 V19 H16 M8,19 H3 V15 M12,8 A4,4 0 1 1 11.99,8"},
            {"halo","M12,2 A10,10 0 1 1 11.99,2 M12,8 A4,4 0 1 1 11.99,8"},
            {"fit", "M3,9 V3 H9 M15,3 H21 V9 M21,15 V21 H15 M9,21 H3 V15 M7,9 H17 V15 H7 Z"},
            {"shot", "M2,9 V5 Q2,3 4,3 H9 M15,3 H20 Q22,3 22,5 V9 M22,15 V19 Q22,21 20,21 H15 M9,21 H4 Q2,21 2,19 V15 M8,12 H16 M12,8 V16"},
            {"speaker", "M3,9 H7 L13,4 V20 L7,15 H3 Z M16,8 Q20,12 16,16 M19,5 Q26,12 19,19"},
            {"mixer", "M3,7 H7 M11,7 H21 M3,17 H13 M17,17 H21 M7,4 H11 V10 H7 Z M13,14 H17 V20 H13 Z"},
            {"mic", "M8,6 A4,4 0 0 1 16,6 V11 A4,4 0 0 1 8,11 Z M5,11 A7,7 0 0 0 19,11 M12,18 V22 M8,22 H16"},
            {"pause","M8,5 V19 M16,5 V19"},
            {"play","M6,4 L20,12 6,20 Z"},
            {"stop","M5,5 H19 V19 H5 Z"},
            {"video", "M3,5 H15 V19 H3 Z M15,10 L21,6 V18 L15,14 M6,9 H9"},
            {"scroll", "M5,8 V3 H19 V8 M5,16 V21 H19 V16 M12,6 V17 M8,13 L12,17 16,13"},
            {"quick", "M14,2 L4,14 H11 L10,22 L20,9 H13 Z"},
            {"timer", "M12,6 A8,8 0 1 1 11.99,6 M10,2 H14 M12,14 L15,10 M18,7 L20,5"},
            {"replay", "M4,3 V9 H10 M4.2,8.6 A9,9 0 1 1 3.4,15"},
            {"pic", "M5,3 H19 Q21,3 21,5 V19 Q21,21 19,21 H5 Q3,21 3,19 V5 Q3,3 5,3 M3,17 L8,12 12,16 16,11 21,16 M15,7 A1.4,1.4 0 1 0 15.01,7"},
            {"paste", "M8,5 H5 V22 H19 V5 H16 M9,2 H15 V7 H9 Z M9,12 H15 M9,16 H14"},
            {"layers", "M2,7 L12,2 22,7 12,12 Z M2,12 L12,17 22,12 M2,17 L12,22 22,17"},
            {"compare", "M12,2 V22 M8,5 H3 V19 H8 M16,5 H21 V19 H16 M6,12 H18 M8,10 L6,12 8,14 M16,10 L18,12 16,14"},
            {"pin", "M8,3 H16 M9,3 V10 L5,15 H19 L15,10 V3 M12,15 V22"},
            {"copy", "M9,8 H19 Q21,8 21,10 V19 Q21,21 19,21 H10 Q8,21 8,19 V10 Q8,8 9,8 M4,15 Q3,15 3,13 V5 Q3,3 5,3 H13 Q15,3 15,4"},
            {"save", "M12,2 V15 M7,10 L12,15 17,10 M4,15 V20 H20 V15"},
            {"pointer", "M4,3 L21,11 13,13 10,21 Z"},
            {"box", "M3,5 H21 V19 H3 Z"},
            {"oval", "M12,4 A10,8 0 1 0 12.01,4 Z"},
            {"line", "M4,20 L20,4"},
            {"mosaic", "M3,3 H21 V21 H3 Z M3,9 H21 M3,15 H21 M9,3 V21 M15,3 V21 M5,5 H7 V7 H5Z M11,11 H13 V13 H11Z M17,17 H19 V19 H17Z M17,5 H19 V7 H17Z M5,17 H7 V19 H5Z"},
            {"arrow", "M4,20 L20,4 H9 M20,4 V15"},
            {"pen", "M4,16 L17,3 Q18,2 19,3 L21,5 Q22,6 21,7 L8,20 3,21 Z M14,6 L18,10"},
            {"eraser", "M3,14 L14,3 Q15,2 16,3 L21,8 Q22,9 21,10 L11,20 H8 L3,15 Z M8,9 L16,17 M10,20 H22"},
            {"highlighter", "M4,16 L16,4 21,9 9,21 Z M6,18 L3,21 H9 M8,12 L13,17"},
            {"text", "M4,7 V4 H20 V7 M12,4 V20 M8,20 H16"},
            {"step", "M12,2 A10,10 0 1 0 12.01,2 M10,10 L13,8 V17 M10,17 H16"},
            {"cover", "M4,6 H20 V18 H4 Z M5,13 L10,7 M6,18 L15,7 M12,17 L20,7 M17,17 L20,13"},
            {"undo", "M9,5 L3,11 9,17 M3,11 H14 Q21,11 21,18"},
            {"redo", "M15,5 L21,11 15,17 M21,11 H10 Q3,11 3,18"},
            {"plus", "M4,12 H20 M12,4 V20"}, {"minus", "M4,12 H20"}, {"close", "M5,5 L19,19 M19,5 L5,19"},
            {"trash", "M3,6 H21 M9,6 V3 H15 V6 M6,6 L7,21 H17 L18,6 M10,10 V17 M14,10 V17"},
            {"key", "M2,5 H22 V19 H2 Z M6,9 H6.4 M10,9 H10.4 M14,9 H14.4 M18,9 H18.4 M8,14 H16"},
            {"accept", "M4,12 L9,17 20,6"},
            {"folder", "M3,6 V19 H21 V7 H11 L9,4 H3 Z M3,10 H21"},
            {"lock", "M5,10 H19 V21 H5 Z M8,10 V7 A4,4 0 1 1 16,7 V10"},
            {"crop", "M6,2 V18 H22 M2,6 H18 V22"},
            {"eye", "M2,12 Q12,-3 22,12 Q12,27 2,12 M12,9 A3,3 0 1 0 12.01,9"},
            {"picker", "M4,20 L5,16 16,5 19,8 8,19 Z M13,5 L19,11 M16,6 L20,2 22,4 18,8"}
        };

        static readonly Dictionary<string,Geometry> glyphs=new Dictionary<string,Geometry>();

        public static FrameworkElement Icon(string key, Brush color, double size = 19)
        {
            Geometry geometry;
            if(!glyphs.TryGetValue(key,out geometry))
            {
                geometry=Geometry.Parse(Lines[key]); geometry.Freeze();
                glyphs.Add(key,geometry);
            }
            var icon = new Path { Data = geometry, Stroke = color,
                StrokeThickness = 1.85, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round };
            var space = new Canvas { Width = 24, Height = 24 };
            space.Children.Add(icon);
            return new Viewbox { Child = space, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        }

        public static TextBlock Label(string text, double size, Brush color, bool bold = false)
        {
            return new TextBlock { Text = text, Foreground = color, FontSize = size, FontFamily = Face,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        }

        public static StackPanel Row(params UIElement[] items)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var item in items) row.Children.Add(item);
            return row;
        }

        public static Border Box(Brush background, double radius, UIElement child, double pad = 0)
        {
            return new Border { Background = background, CornerRadius = new CornerRadius(radius),
                Padding = new Thickness(pad), Child = child };
        }

        public static Border Rule()
        {
            return new Border { Background = Paint("#45485B"), Width = 1, Height = 19,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 5, 0) };
        }

        static readonly ControlTemplate template = (ControlTemplate)XamlReader.Parse(
            @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
              <Grid Background='Transparent'>
                <Border Background='{TemplateBinding Background}' CornerRadius='7'/>
                <Border x:Name='glow' CornerRadius='7'/>
                <Border x:Name='ring' CornerRadius='7' BorderThickness='2'/>
                <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
              </Grid>
              <ControlTemplate.Triggers>
                <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='glow' Property='Background' Value='#288997DA'/></Trigger>
                <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='ring' Property='BorderBrush' Value='#8680FF'/></Trigger>
                <Trigger Property='IsPressed' Value='True'><Setter TargetName='glow' Property='Background' Value='#40645ADE'/></Trigger>
                <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.34'/></Trigger>
              </ControlTemplate.Triggers>
              </ControlTemplate>");

        public static Button Button(string name, UIElement body, Action click, Brush background = null)
        {
            var b = new Button { Content = body, Template = template, ToolTip = name, Cursor = Cursors.Hand,
                Background = background ?? Brushes.Transparent, Padding = new Thickness(0), Margin = new Thickness(1) };
            AutomationProperties.SetName(b, name);
            ToolTipService.SetInitialShowDelay(b, 280);
            b.Click += (s, e) => click();
            return b;
        }

        public static Button Command(string icon, string title, Action click, string text = "",
            Brush ink = null, Brush bg = null)
        {
            var color = ink ?? White;
            var row = Row(Icon(icon, color));
            if (text != "")
            {
                var label = Label(text, 13, color, true);
                label.Margin = new Thickness(6,0,0,0);
                row.Children.Add(label);
            }
            var b = Button(title, row, click, bg);
            b.Height = 36;
            if (text == "") b.Width = 36;
            else b.Padding = new Thickness(11,0,11,0);
            return b;
        }

        public static MenuItem Menu(string label,Action click,string key="")
        {
            var item=new MenuItem { Header=label,InputGestureText=key,FontFamily=Face,Padding=new Thickness(6,4,6,4) };
            item.Click+=(s,e)=>click();
            return item;
        }

        public static void Place(Canvas layer, FrameworkElement item, double x, double y)
        {
            if (item.Parent == null) layer.Children.Add(item);
            Canvas.SetLeft(item, x);
            Canvas.SetTop(item, y);
        }
    }
}
