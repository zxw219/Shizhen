using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Shizhen
{
    internal sealed class OptionsWindow : Window
    {
        readonly Hotkeys hotkeys;
        readonly bool saved;
        readonly Button[] record=new Button[Options.Commands.Length],toggle=new Button[Options.Commands.Length];
        readonly int[] previous=new int[Options.Commands.Length];
        readonly StackPanel quick=Ui.Row(Ui.Label("截图单键",13,Ui.Accent,true));
        readonly CheckBox privacy,tray;
        readonly Button swap;
        readonly TextBlock feedback=Ui.Label("",13,Ui.Muted);
        readonly Brush error=Ui.Paint("#B52B37");
        int listening=-1,other=-1;
        public Options Value { get; private set; }
        public bool Persist { get; private set; }
        public Action<Options,bool> SaveSettings;
        internal string Message { get { return feedback.Text; } }

        public OptionsWindow(Options current,bool keep,Hotkeys bindings=null)
        {
            hotkeys=bindings;
            saved=keep;
            Title="拾帧 "+typeof(Program).Assembly.GetName().Version.ToString(3)+" · 快捷键和隐私";
            Background=Ui.White; FontFamily=Ui.Face;
            ResizeMode=ResizeMode.NoResize; WindowStartupLocation=WindowStartupLocation.CenterOwner;
            Width=Math.Min(538,SystemParameters.WorkArea.Width);
            Height=Math.Min(604,SystemParameters.WorkArea.Height);
            UseLayoutRounding=true;
            var root=new DockPanel();
            Content=root;
            var panel=new StackPanel {Margin=new Thickness(24,16,24,10),Background=Ui.White};
            var header=new DockPanel();
            var reset=Ui.Command("replay","恢复五组默认按键，不更改隐私选项",()=>Fill(new Options()),"默认按键",Ui.Accent);
            DockPanel.SetDock(reset,Dock.Right); header.Children.Add(reset);
            header.Children.Add(Ui.Label("全局快捷键",20,Ui.Ink,true));
            panel.Children.Add(header);
            var note=Ui.Label("点按键框后直接按键，或点 ▾ 选择。F1 默认进入截图标注。",13,Ui.Muted);
            note.TextWrapping=TextWrapping.Wrap;
            panel.Children.Add(note);
            foreach(int k in new[]{0,1,7,Options.PrintScreen})
            {
                int key=k;
                var preset=Ui.Button("将截取屏幕设为 "+Options.Names[k],Ui.Label(Options.Names[k],13,Ui.Ink,true),
                    ()=>Assign(0,Options.Single,key),Ui.White);
                preset.Tag=key;
                preset.Padding=new Thickness(12,5,12,5); preset.Margin=new Thickness(9,0,0,0);
                quick.Children.Add(preset);
            }
            var shortcuts=Ui.Box(Ui.Soft,10,quick,9);
            shortcuts.Padding=new Thickness(13,8,8,8); shortcuts.Margin=new Thickness(0,12,0,7);
            panel.Children.Add(shortcuts);

            var icons=new[]{"shot","quick","compare","video","scroll"};
            for(int n=0;n<record.Length;n++)
            {
                int i=n;
                string name=Options.Commands[i];
                var row=new DockPanel {Margin=new Thickness(0,3,0,3)};
                var caption=Ui.Row(Ui.Icon(icons[i],Ui.Accent,18),Ui.Label(name,14,Ui.Ink,true));
                ((TextBlock)caption.Children[1]).Margin=new Thickness(10,0,0,0);
                caption.Width=122;
                row.Children.Add(caption);
                toggle[i]=Ui.Button(name,Ui.Label("",13,Ui.Muted),()=>Toggle(i));
                toggle[i].Width=48; toggle[i].Height=34;
                DockPanel.SetDock(toggle[i],Dock.Right); row.Children.Add(toggle[i]);
                Button menu=null;
                menu=Ui.Button("选择"+name+"按键",Ui.Label("▾",15,Ui.Ink),()=>OpenMenu(i,menu),Ui.Paper);
                menu.Width=32; menu.Height=34;
                DockPanel.SetDock(menu,Dock.Right); row.Children.Add(menu);
                record[i]=Ui.Button(name,Ui.Label("",13,Ui.Ink,true),()=>Listen(i),Ui.Paper);
                record[i].Height=34;
                row.Children.Add(record[i]);
                panel.Children.Add(row);
            }

            var status=new DockPanel {MinHeight=38,Margin=new Thickness(24,0,24,0)};
            swap=Ui.Button("交换冲突的快捷键",Ui.Label("交换按键",13,Ui.Accent,true),Swap,Ui.Soft);
            swap.Padding=new Thickness(10,6,10,6);
            DockPanel.SetDock(swap,Dock.Right); status.Children.Add(swap);
            feedback.TextWrapping=TextWrapping.Wrap;
            AutomationProperties.SetLiveSetting(feedback,AutomationLiveSetting.Polite);
            status.Children.Add(feedback);
            panel.Children.Add(new Border {Background=Ui.Line,Height=1,Margin=new Thickness(0,10,0,10)});
            panel.Children.Add(Ui.Label("截图和隐私",16,Ui.Ink,true));
            tray=Choice("从主窗口截图后也留在托盘，单击图标唤回",current.StayHidden);
            privacy=Choice("不保留历史图片，并清空已有记录",current.Private);
            panel.Children.Add(tray); panel.Children.Add(privacy);
            var detail=Ui.Label("同区对比会暂存一张基准图。清空记录不影响贴图和系统剪贴板。",12,Ui.Muted);
            detail.TextWrapping=TextWrapping.Wrap; detail.Margin=new Thickness(22,0,0,0);
            panel.Children.Add(detail);

            var bar=new DockPanel {Margin=new Thickness(20,0,20,10)};
            var apply=Ui.Command("accept","保存并应用，下次启动沿用",()=>Apply(true),"保存并应用",Ui.White,Ui.Accent);
            DockPanel.SetDock(apply,Dock.Right); bar.Children.Add(apply);
            var once=Ui.Button(keep?"移除偏好文件，改为仅本次应用":"本次运行应用，退出后不保存",
                Ui.Label(keep?"不再记住…":"仅本次应用",13,Ui.Ink,true),()=>Apply(false),Ui.Paper);
            once.Padding=new Thickness(12,0,12,0); once.Margin=new Thickness(1,1,10,1);
            DockPanel.SetDock(once,Dock.Right); bar.Children.Add(once);
            var cancel=Ui.Button("放弃更改并关闭",Ui.Label("取消",13,Ui.Muted),Close);
            cancel.Width=52; cancel.HorizontalAlignment=HorizontalAlignment.Left; bar.Children.Add(cancel);
            var actions=new StackPanel();
            actions.Children.Add(status); actions.Children.Add(bar);
            var footer=new Border {Child=actions,BorderBrush=Ui.Line,BorderThickness=new Thickness(0,1,0,0)};
            DockPanel.SetDock(footer,Dock.Bottom); root.Children.Add(footer);
            root.Children.Add(new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=panel});
            Fill(current);
            if(hotkeys!=null)
                for(int i=0;i<record.Length;i++)
                    if(current.Enabled(i) && !hotkeys.Bound(i)) { Unavailable(i,current,false); break; }
            PreviewKeyDown+=OnKey;
            PreviewKeyUp+=(s,e)=>{
                if(listening>=0 && e.Key==Key.Snapshot) { Receive(e.Key,Keyboard.Modifiers); e.Handled=true; }
            };
            Deactivated+=(s,e)=>{ if(listening>=0) Finish(); };
        }

        static CheckBox Choice(string label,bool on)
        {
            return new CheckBox {Content=label,IsChecked=on,Margin=new Thickness(0,9,0,4),FontSize=13,Foreground=Ui.Ink};
        }

        void OpenMenu(int i,Button anchor)
        {
            Finish();
            var menu=new ContextMenu {PlacementTarget=anchor,Placement=PlacementMode.Bottom};
            foreach(int n in new[]{0,1,7,Options.PrintScreen})
            {
                int key=n;
                menu.Items.Add(Ui.Menu(Options.Names[n],()=>Assign(i,Options.Single,key)));
            }
            menu.Items.Add(new Separator());
            foreach(int n in new[]{Options.Single,5,6,7,0,1,2,8})
            {
                int prefix=n;
                var group=new MenuItem {Header=n==Options.Single?"所有单键":Options.Prefixes[n]+"  +",FontFamily=Ui.Face};
                group.Items.Add(new Separator());
                group.SubmenuOpened+=(s,e)=>{
                    if(group.Items.Count!=1 || !(group.Items[0] is Separator)) return;
                    group.Items.Clear();
                    PopulateKeys(group,i,prefix);
                };
                menu.Items.Add(group);
            }
            menu.Items.Add(new Separator());
            var defaults=new Options();
            menu.Items.Add(Ui.Menu("恢复默认",()=>Assign(i,defaults.Prefix[i],defaults.Key[i]),defaults.Label(i)));
            menu.IsOpen=true;
        }

        internal void PopulateKeys(MenuItem group,int row,int prefix)
        {
            var letters=new MenuItem {Header="字母"};
            var numbers=new MenuItem {Header="数字和小键盘"};
            var extended=new MenuItem {Header="F13 – F24"};
            var symbols=new MenuItem {Header="标点符号"};
            var others=new MenuItem {Header="其他键"};
            for(int j=0;j<Options.Names.Length;j++)
            {
                if(!Options.Allowed(prefix,j)) continue;
                int k=j;
                string name=Options.Names[k];
                var parent=Options.ExtendedFunction(k)?extended:Options.Allowed(Options.Single,k)?group:
                    name.Length==1 && Char.IsLetter(name[0])?letters:
                    Char.IsDigit(name[0]) || name.StartsWith("NumPad",StringComparison.Ordinal)?numbers:
                    name.Length==1?symbols:others;
                var item=Ui.Menu(name,()=>Assign(row,prefix,k));
                item.IsChecked=Value.Prefix[row]==prefix && Value.Key[row]==k;
                parent.Items.Add(item);
            }
            group.Items.Add(extended);
            if(prefix==Options.Single) return;
            group.Items.Insert(0,letters);
            group.Items.Insert(1,numbers);
            group.Items.Insert(2,symbols);
            group.Items.Insert(3,others);
            group.Items.Insert(4,new Separator());
        }

        void Fill(Options current)
        {
            Value=current.Copy();
            for(int i=0;i<record.Length;i++) previous[i]=Value.Enabled(i)?Value.Prefix[i]:-1;
            Finish();
        }

        void Feedback(string message,bool failed=false)
        {
            feedback.Foreground=failed?error:Ui.Muted;
            feedback.Text=message;
        }

        void Refresh()
        {
            foreach(var item in quick.Children)
            {
                var button=item as Button;
                if(button==null) continue;
                bool selected=Value.Prefix[0]==Options.Single && Value.Key[0]==(int)button.Tag;
                button.Background=selected?Ui.Accent:Ui.White;
                ((TextBlock)button.Content).Foreground=selected?Ui.White:Ui.Ink;
            }
            for(int i=0;i<record.Length;i++)
            {
                bool active=i==listening,on=Value.Enabled(i);
                var label=(TextBlock)record[i].Content;
                label.Text=active?"请按新的快捷键…":on?Value.Label(i):"点击设置";
                label.Foreground=active?Ui.White:on?Ui.Ink:Ui.Muted;
                record[i].Background=active?Ui.Accent:Ui.Paper;
                string name=Options.Commands[i]+"，"+label.Text;
                record[i].ToolTip=active?"Esc 取消，Delete 停用":name+"。点击后按新键";
                AutomationProperties.SetName(record[i],name);
                AutomationProperties.SetHelpText(record[i],(string)record[i].ToolTip);
                var action=(TextBlock)toggle[i].Content;
                action.Text=on?"停用":"启用"; action.Foreground=on?Ui.Muted:Ui.Accent;
                AutomationProperties.SetName(toggle[i],action.Text+Options.Commands[i]+"快捷键");
            }
            swap.Visibility=other>=0?Visibility.Visible:Visibility.Collapsed;
        }

        void Finish(string note=null)
        {
            listening=other=-1;
            Feedback(note??"支持单键，或搭配 Ctrl、Alt、Shift 中任意组合。全局生效。");
            Refresh();
        }

        internal void Listen(int i)
        {
            if(listening==i) { Finish(); return; }
            listening=i; other=-1;
            Feedback("按新键录入，Esc 取消，Delete 停用。也可以点右侧菜单。");
            Refresh();
        }

        void OnKey(object sender,KeyEventArgs e)
        {
            Key key=e.Key==Key.System?e.SystemKey:e.Key==Key.ImeProcessed?e.ImeProcessedKey:e.Key;
            if(listening<0)
            {
                if(key==Key.Escape && !e.IsRepeat) { Close(); e.Handled=true; }
                return;
            }
            if(key==Key.Tab || key==Key.F4 && Keyboard.Modifiers==ModifierKeys.Alt) { Finish(); return; }
            e.Handled=true;
            if(!e.IsRepeat) Receive(key,Keyboard.Modifiers);
        }

        internal void Receive(Key key,ModifierKeys modifiers)
        {
            if(listening<0) return;
            if(key==Key.Escape) { Finish(); return; }
            if(key==Key.Enter && modifiers==ModifierKeys.None && other>=0) { Swap(); return; }
            if(key==Key.Back || key==Key.Delete) { Assign(listening,Options.Off,Value.Key[listening]); return; }
            if(key==Key.LeftShift || key==Key.RightShift || key==Key.LeftAlt || key==Key.RightAlt ||
                key==Key.LeftCtrl || key==Key.RightCtrl) return;
            int prefix,index;
            if(Options.ParseKey(key,modifiers,out prefix,out index)) Assign(listening,prefix,index);
            else
            {
                other=-1; Refresh();
                Feedback(key==Key.F12?"Windows 保留了 F12，请换一个功能键。":
                    (modifiers&ModifierKeys.Windows)!=0?"Win 组合键由系统保留，请改用 Ctrl、Alt 或 Shift。":
                    modifiers==ModifierKeys.Control && (key==Key.C || key==Key.X || key==Key.V || key==Key.Z)?
                    "为保留复制、粘贴、剪切和撤销，请再加一个修饰键。":
                    "可单按 F1 等功能键或 Print Screen。字母、数字和标点请搭配 Ctrl、Alt 或 Shift。",true);
            }
        }

        public void RecordExisting(int prefix,int key)
        {
            if(listening>=0) Assign(listening,prefix,key);
        }

        internal void Toggle(int i)
        {
            if(Value.Enabled(i)) Assign(i,Options.Off,Value.Key[i]);
            else if(previous[i]<0) Listen(i);
            else Assign(i,previous[i],Value.Key[i]);
        }

        internal void Assign(int row,int prefix,int key)
        {
            if(!Options.Allowed(prefix,key)) throw new ArgumentException("不支持的快捷键。");
            int occupied=Value.Find(prefix,key);
            if(occupied>=0 && occupied!=row)
            {
                listening=row; other=occupied;
                string action=Value.Enabled(row)?"交换按键":"移到这里";
                Feedback(Value.Label(occupied)+" 已用于「"+Options.Commands[occupied]+"」。按 Enter "+
                    (Value.Enabled(row)?"交换。":"移到这里。"),true);
                ((TextBlock)swap.Content).Text=action;
                AutomationProperties.SetName(swap,action);
                Refresh();
                return;
            }
            var next=Value.Copy();
            next.Prefix[row]=prefix; next.Key[row]=key;
            if(hotkeys!=null && !hotkeys.Available(next,row)) { Unavailable(row,next); return; }
            if(Value.Enabled(row)) previous[row]=Value.Prefix[row];
            Value=next;
            string note=Options.Commands[row]+(next.Enabled(row)?"  ·  "+next.Label(row):"的快捷键已停用");
            if(prefix==Options.Single && key==0) note+="。保存后 F1 会在所有应用中生效。";
            if(prefix==Options.Single && key==Options.PrintScreen) note+="。若系统仍弹出截图，可改用 F1 或检查 Windows 的键盘设置。";
            if(prefix==0 && key==5) note+="。录屏画笔切换也会使用此键。";
            Finish(note);
        }

        internal void Swap()
        {
            if(other<0 || listening<0) return;
            int a=listening,b=other;
            var next=Value.Copy();
            next.Prefix[a]=Value.Prefix[b]; next.Key[a]=Value.Key[b];
            next.Prefix[b]=Value.Prefix[a];
            if(Value.Enabled(a)) next.Key[b]=Value.Key[a];
            if(hotkeys!=null)
                foreach(int i in new[]{a,b}) if(!hotkeys.Available(next,i)) { Unavailable(i,next); return; }
            previous[b]=Value.Prefix[b];
            Value=next;
            Finish(Options.Commands[a]+"  ·  "+Value.Label(a)+"      "+Options.Commands[b]+"  ·  "+Value.Label(b));
        }

        void Unavailable(int row,Options next,bool retry=true)
        {
            listening=retry?row:-1; other=-1;
            Refresh();
            Feedback(next.Prefix[row]==Options.Single && next.Key[row]==0?
                "F1 已被占用。请在其他软件中释放 F1 后再点一次 F1，或换用 F2。":
                next.Prefix[row]==Options.Single && next.Key[row]==Options.PrintScreen?
                Options.Commands[row]+" 的 Print Screen 已被占用。可选 F1，或检查 Windows「辅助功能 → 键盘」的截图开关。":
                Options.Commands[row]+" 的 "+next.Label(row)+" 已被占用，请换键或停用。",true);
        }

        internal bool TryApply(bool persist)
        {
            if(listening>=0) { Feedback("请完成改键，或按 Esc 放弃当前改动。",true); return false; }
            Value.Private=privacy.IsChecked==true;
            Value.StayHidden=tray.IsChecked==true;
            try
            {
                int denied=hotkeys.Apply(Value,()=>SaveSettings(Value,persist));
                if(denied>=0) { Unavailable(denied,Value); return false; }
                Persist=persist;
                return true;
            }
            catch(Exception ex) { Feedback("未应用，更改已保留。"+ex.Message,true); return false; }
        }

        void Apply(bool persist)
        {
            if(saved && !persist && MessageBox.Show(this,"本次仍使用这些设置。移除已保存的偏好，下次启动恢复默认设置？",
                "不再记住设置",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            if(TryApply(persist)) DialogResult=true;
        }
    }
}
