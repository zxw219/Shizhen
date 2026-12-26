using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Shizhen
{
    internal sealed class RecordTools
    {
        readonly Dictionary<Tool,Button> pens=new Dictionary<Tool,Button>();
        readonly Button undo,redo,clear,applyText;
        readonly StackPanel drawing=Ui.Row(), shapes=Ui.Row(), edits=Ui.Row(), style=Ui.Row();
        readonly FrameworkElement groupRule=Ui.Rule(), styleRule=Ui.Rule();
        readonly StackPanel entry=Ui.Row(), hints=Ui.Row();
        readonly TextBlock textHint=Ui.Label("",12,Ui.Quiet);
        internal readonly Button FitText;
        Point placement;
        Mark revision;
        internal bool Revising { get { return revision!=null; } }
        readonly Board board;
        readonly Action expand;
        readonly Recording settings;
        Action<SoundMix,bool> meters=delegate { };
        public readonly StackPanel Actions=Ui.Row(),Palette=Ui.Row(),Mixer=Ui.Row(),TextRow=Ui.Row();
        internal readonly TextBox Note=new TextBox {Width=360,MaxLength=96,FontSize=14,FontFamily=Ui.Face,
            Foreground=Ui.White,CaretBrush=Ui.White,Background=Ui.Paint("#343950"),BorderBrush=Ui.Paint("#6B7395"),
            BorderThickness=new Thickness(1),Padding=new Thickness(8,5,8,5),VerticalAlignment=VerticalAlignment.Center};
        public readonly Button Toggle, MixButton;
        public readonly InkLayer Ink;
        public volatile bool Pointer, Halo;
        public bool Writing { get { return TextRow.Visibility==Visibility.Visible; } }
        public bool Painting { get { return Palette.Visibility==Visibility.Visible; } }

        public bool Mixing { get { return Mixer.Visibility==Visibility.Visible; } }

        public RecordTools(Rect bounds,Recording options,Action resize)
        {
            expand=resize;
            settings=options;
            Sound sources=settings.Sources;
            Pointer=settings.Pointer; Halo=settings.Halo;
            Ink=new InkLayer(bounds,options);
            Ink.LeavePen=()=>SetPainting(false);
            board=Ink.Canvas;
            if((sources&Sound.System)!=0) AudioButton(Sound.System,"speaker","系统");
            if((sources&Sound.Microphone)!=0) AudioButton(Sound.Microphone,"mic","麦克风");
            Mixer.Visibility=Visibility.Collapsed;
            Mixer.HorizontalAlignment=HorizontalAlignment.Center;
            Mixer.Margin=new Thickness(0,4,0,5);
            MixButton=Ui.Command("mixer","录制音量  M",()=>ShowMixer(!Mixing));
            if(sources!=Sound.None)
            {
                Actions.Children.Add(MixButton);
                Actions.Children.Add(Ui.Rule());
            }
            var cursor=new CheckBox { Content="指针",IsChecked=Pointer,Foreground=Ui.White,FontFamily=Ui.Face,
                Height=32,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5,0,5,0),
                ToolTip="切换指针显示" };
            var halo=Ui.Command("halo","切换录制画面中的指针光圈",()=>Halo=!Halo);
            halo.IsEnabled=Pointer;
            halo.Background=Halo?Ui.Accent:Brushes.Transparent;
            halo.Click+=(s,e)=>halo.Background=Halo?Ui.Accent:Brushes.Transparent;
            cursor.Click+=(s,e)=>halo.IsEnabled=Pointer=cursor.IsChecked==true;
            Actions.Children.Add(cursor); Actions.Children.Add(halo);
            Toggle=Ui.Command("pen","画笔标注  P    ·    右键或 Esc 返回操作",()=>SetPainting(!Painting),"画笔");
            Actions.Children.Add(Toggle);
            Actions.Children.Add(Ui.Rule());
            Actions.HorizontalAlignment=HorizontalAlignment.Center;

            Palette.Visibility=Visibility.Collapsed;
            Palette.HorizontalAlignment=HorizontalAlignment.Center;
            Palette.Margin=new Thickness(0,2,0,5);
            Pen(Tool.Pointer,"移动和调整标注  V    选中后 Delete 删除，Ctrl+D 复制");
            Pen(Tool.Pen,"画笔  P"); Pen(Tool.Arrow,"箭头  A"); Pen(Tool.Line,"直线  S"); Pen(Tool.Box,"矩形  R");
            Pen(Tool.Oval,"椭圆  O"); Pen(Tool.Highlighter,"荧光笔  H"); Pen(Tool.Step,"步骤编号  N");
            Pen(Tool.Spotlight,"聚光  J    框选一处或多处重点");
            Pen(Tool.Text,"文字  T    输入后单击画面放置");
            Pen(Tool.Eraser,"橡皮擦  E    拖动擦除标注");
            Ui.PaletteRow(board,style,true);
            undo=Ui.Command("undo","撤销  Ctrl+Z",()=>board.Rewind(false));
            redo=Ui.Command("redo","重做  Ctrl+Y",()=>board.Rewind(true));
            clear=Ui.Command("trash","清空笔迹  可撤销",()=>{ if(board.Active>=0) board.Remove(); else board.ClearMarks(); });
            edits.Children.Add(undo); edits.Children.Add(redo); edits.Children.Add(clear);
            drawing.Children.Add(shapes); drawing.Children.Add(groupRule); drawing.Children.Add(edits);
            Palette.Children.Add(drawing); Palette.Children.Add(styleRule); Palette.Children.Add(style);
            foreach(var row in new[]{shapes,edits,drawing,style,entry,hints})
                row.HorizontalAlignment=HorizontalAlignment.Center;
            style.Height=38;
            TextRow.HorizontalAlignment=HorizontalAlignment.Center;
            TextRow.Height=45; TextRow.Visibility=Visibility.Collapsed;
            AutomationProperties.SetName(Note,"要标注的文字");
            entry.Children.Add(Ui.Label("标注文字    ",13,Ui.White,true));
            entry.Children.Add(Note);
            hints.Children.Add(textHint);
            applyText=Ui.Command("accept","确认修改文字  Enter",UpdateText,"应用",Ui.White,Ui.Accent);
            applyText.Visibility=Visibility.Collapsed;
            hints.Children.Add(applyText);
            FitText=Ui.Command("fit","按录制区域调整换行和字号",()=>PutText(true),"适配文字",Ui.White,Ui.Accent);
            FitText.Visibility=Visibility.Collapsed;
            hints.Children.Add(FitText);
            TextRow.Children.Add(entry);
            TextRow.Children.Add(hints);
            Note.TextChanged+=(s,e)=>ResetHint();
            board.TypeHere=(point,previous)=>{
                if(!String.IsNullOrEmpty(previous))
                {
                    revision=board.Current.Items[board.Active];
                    Note.Text=previous;
                    Refresh();
                    if(Note.IsVisible) { Note.Focus(); Note.SelectAll(); }
                    return;
                }
                if(String.IsNullOrWhiteSpace(Note.Text))
                {
                    if(Note.IsVisible) Note.Focus();
                    return;
                }
                placement=point;
                PutText(false);
            };
            board.Changed+=Refresh;
            Refresh();
        }

        internal void Reflow(double width,bool split)
        {
            Actions.Height=split?44:38;
            foreach(UIElement child in Actions.Children)
                if(child is Border) child.Visibility=split?Visibility.Collapsed:Visibility.Visible;
            Toggle.Padding=new Thickness(width<400?4:11,0,width<400?4:11,0);
            bool stackInputs=width<580 && Mixer.Children.Count>1;
            Mixer.Orientation=stackInputs?Orientation.Vertical:Orientation.Horizontal;
            if(Mixer.Children.Count>1) Mixer.Children[1].Visibility=stackInputs?Visibility.Collapsed:Visibility.Visible;
            Palette.Orientation=width<854?Orientation.Vertical:Orientation.Horizontal;
            styleRule.Visibility=width<854?Visibility.Collapsed:Visibility.Visible;
            drawing.Orientation=width<480?Orientation.Vertical:Orientation.Horizontal;
            groupRule.Visibility=width<480?Visibility.Collapsed:Visibility.Visible;
            bool stackText=width<780;
            TextRow.Orientation=stackText?Orientation.Vertical:Orientation.Horizontal;
            TextRow.Height=stackText?82:45;
            entry.Height=hints.Height=stackText?40:45;
            Note.Width=Math.Min(360,width-90);
        }

        internal void UpdateText() { if(Revising) PutText(false); }

        void PutText(bool fit)
        {
            if(board.Busy || String.IsNullOrWhiteSpace(Note.Text)) return;
            bool revise=Revising;
            if(!board.EnterText(revise?revision.Points[0]:placement,revise?Note.Text:Note.Text.Trim(),
                revise?revision.WrapWidth:480,fit))
            {
                textHint.Text=fit?"    请缩短文字或分段    ":"    放不下，请适配或分段    ";
                textHint.Foreground=Ui.Paint("#FFCB7F");
                FitText.Visibility=fit?Visibility.Collapsed:Visibility.Visible;
                return;
            }
            Note.Clear();
            if(!revise) board.Use(Tool.Pen);
        }

        void ResetHint()
        {
            FitText.Visibility=Visibility.Collapsed;
            textHint.Foreground=Ui.Quiet;
            textHint.Text=Revising?"    Enter 应用  ·  Esc 取消    ":"    输入后单击画面放置  ·  Esc 取消";
        }

        internal void ShowMixer(bool value)
        {
            Mixer.Visibility=value?Visibility.Visible:Visibility.Collapsed;
            MixButton.Background=value?Ui.Accent:Brushes.Transparent;
            expand();
        }

        void AudioButton(Sound source,string icon,string title)
        {
            if(Mixer.Children.Count>0) Mixer.Children.Add(Ui.Rule());
            var volume=RecordDialog.Volume(settings,source,true);
            var gain=Ui.Row(Ui.Icon(icon,Ui.Quiet,17),Ui.Label("  "+title+"    ",13,Ui.White,true),volume);
            gain.Height=36;
            gain.Margin=new Thickness(12,0,12,0);
            Mixer.Children.Add(gain);
            var label=Ui.Label(title,12,Ui.White,true);
            var level=new Border { Width=0,Background=Ui.Paint("#55DCB4"),HorizontalAlignment=HorizontalAlignment.Left };
            var block=new StackPanel { Width=title.Length==3?41:30,Margin=new Thickness(5,0,0,0) };
            block.Children.Add(label);
            block.Children.Add(new Border { Background=Ui.Paint("#575C72"),Height=3,Child=level,Margin=new Thickness(0,3,0,0) });
            Action<SoundMix,bool> refresh=null;
            var button=Ui.Button(title,Ui.Row(Ui.Icon(icon,Ui.White,18),block),()=>{
                settings.ToggleMute(source);
                refresh(null,false);
            });
            button.Height=36; button.Padding=new Thickness(6,0,6,0);
            Actions.Children.Add(button);
            bool initialized=false;
            var normal=level.Background;
            var hot=Ui.Paint("#FF9666");
            refresh=(mix,paused)=>{
                bool enabled=(settings.Active&source)!=0;
                bool lost=mix!=null && (mix.Lost&source)!=0;
                bool zero=settings.Gain(source)==0;
                int peak=mix==null?0:mix.Peak(source);
                level.Width=enabled && !zero && !paused && !lost ? block.Width*Math.Sqrt(peak/32768.0):0;
                level.Background=peak>=32000?hot:normal;
                string text=lost?"断开":!enabled?"静音":zero?"0%":title;
                if (initialized && label.Text==text) return;
                initialized=true;
                label.Text=text; label.Foreground=lost?Ui.Paint("#FFABA8"):enabled?Ui.White:Ui.Quiet;
                button.IsEnabled=!lost;
                gain.IsEnabled=enabled && !lost; gain.Opacity=gain.IsEnabled?1:.45;
                button.Background=enabled && !lost?Brushes.Transparent:Ui.Paint("#523542");
                button.ToolTip=AudioInput.Label(source)+(lost?"已断开":!enabled?" · 点击恢复":zero?" · 音量为零，打开混音调高音量":" · 点击静音");
                AutomationProperties.SetName(button,(string)button.ToolTip);
            };
            meters+=refresh;
            refresh(null,false);
        }

        public void Levels(SoundMix mix,bool paused) { meters(mix,paused); }

        void Pen(Tool mode,string title)
        {
            var button=Ui.Command(mode.ToString().ToLowerInvariant(),title,()=>Choose(mode));
            button.Width=30;
            pens.Add(mode,button);
            shapes.Children.Add(button);
        }

        void Choose(Tool mode)
        {
            board.Use(mode);
            if(Writing && Note.IsVisible) { Note.Focus(); Note.SelectAll(); }
        }

        void Refresh()
        {
            if(Revising && (board.Active<0 || board.Current.Items[board.Active]!=revision))
            {
                revision=null;
                Note.Clear();
            }
            bool text=Painting && (board.Tool==Tool.Text || Revising);
            if(text!=Writing || Revising!=(applyText.Visibility==Visibility.Visible))
            {
                TextRow.Visibility=text?Visibility.Visible:Visibility.Collapsed;
                applyText.Visibility=Revising?Visibility.Visible:Visibility.Collapsed;
                ResetHint();
                expand();
            }
            undo.IsEnabled=board.CanUndo; redo.IsEnabled=board.CanRedo; clear.IsEnabled=board.Current.Items.Count>0;
            string action=board.Active>=0?"删除所选标注  Delete":"清空笔迹  可撤销";
            if((string)clear.ToolTip!=action) { clear.ToolTip=action; AutomationProperties.SetName(clear,action); }
            foreach(var pair in pens) pair.Value.Background=pair.Key==board.Tool?Ui.Accent:Brushes.Transparent;
        }

        public void SetPainting(bool value)
        {
            if(Painting==value) return;
            try
            {
                Ink.Paint(value);
                ShowPalette(value);
                expand();
            }
            catch(Exception ex) { Ink.Failed(ex); }
        }

        internal void ShowPalette(bool value)
        {
            if(!value && board.Active>=0) board.Use(Tool.Pointer);
            Palette.Visibility=value?Visibility.Visible:Visibility.Collapsed;
            Toggle.Background=value?Ui.Accent:Brushes.Transparent;
            Toggle.Content=Ui.Row(Ui.Icon(value?"pointer":"pen",Ui.White),Ui.Label(value?"  操作":"  画笔",13,Ui.White,true));
            Toggle.ToolTip=value?"操作下方应用并保留笔迹  Esc":"打开画笔标注  P";
            AutomationProperties.SetName(Toggle,(string)Toggle.ToolTip);
            Refresh();
        }

        public bool KeyPressed(Key key,ModifierKeys mods)
        {
            if (mods==ModifierKeys.Control && (key==Key.Z || key==Key.Y)) { board.Rewind(key==Key.Y); return true; }
            if(Painting && board.Active>=0)
            {
                if(mods==ModifierKeys.Control && key==Key.D) { board.Duplicate(); return true; }
                if(mods==ModifierKeys.None && key==Key.Delete) { board.Remove(); return true; }
                if(mods==ModifierKeys.None || mods==ModifierKeys.Shift)
                {
                    int n=mods==ModifierKeys.Shift?10:1;
                    switch(key)
                    {
                        case Key.Left: board.Nudge(new Vector(-n,0)); return true;
                        case Key.Right: board.Nudge(new Vector(n,0)); return true;
                        case Key.Up: board.Nudge(new Vector(0,-n)); return true;
                        case Key.Down: board.Nudge(new Vector(0,n)); return true;
                    }
                }
            }
            if (mods!=ModifierKeys.None) return false;
            if (key==Key.Escape && Writing) { Note.Clear(); Choose(Revising?Tool.Pointer:Tool.Pen); return true; }
            if (key==Key.Escape && Painting) { SetPainting(false); return true; }
            if (key==Key.Escape && Mixing || key==Key.M && settings.Sources!=Sound.None && MixButton.IsEnabled)
            { ShowMixer(!Mixing); return true; }
            Tool mode;
            switch(key)
            {
                case Key.V: mode=Tool.Pointer; break;
                case Key.P: mode=Tool.Pen; break;
                case Key.S: mode=Tool.Line; break;
                case Key.T: mode=Tool.Text; break;
                case Key.E: mode=Tool.Eraser; break;
                case Key.OemOpenBrackets: board.ChangeWeight(-1); return true;
                case Key.OemCloseBrackets: board.ChangeWeight(1); return true;
                case Key.A: mode=Tool.Arrow; break;
                case Key.R: mode=Tool.Box; break;
                case Key.O: mode=Tool.Oval; break;
                case Key.H: mode=Tool.Highlighter; break;
                case Key.J: mode=Tool.Spotlight; break;
                case Key.N: mode=Tool.Step; break;
                default: return false;
            }
            if(!Painting) SetPainting(true);
            Choose(mode);
            return true;
        }
    }
}
