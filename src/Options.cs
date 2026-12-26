using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Shizhen
{
    internal sealed class Options
    {
        // The order is shared with Job, hotkey ids and saved settings.
        public static readonly string[] Commands={"截取屏幕","快取复制","同区对比","录屏 / GIF","长截图"};
        public const int Off=3, Single=4;
        public static readonly string[] Prefixes={"Ctrl + Shift","Ctrl + Alt","Alt + Shift","关闭","单键  F2 – F11"};
        public static readonly uint[] Modifiers={6,3,5,0,0};
        public static readonly string[] Names=Enumerable.Range(1,11).Select(i=>"F"+i)
            .Concat("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789".Select(c=>c.ToString())).ToArray();
        public static readonly string[] SingleKeys=Names.Skip(1).Take(10).ToArray();
        public readonly int[] Prefix=new int[Commands.Length], Key=Enumerable.Range(0,Commands.Length).ToArray();
        public bool Private, StayHidden;
        public uint Code(int i)
        {
            string key=Names[Key[i]];
            return key.Length==1?key[0]:(uint)(112+Key[i]);
        }
        public bool Enabled(int i) { return Prefix[i]!=Off; }
        public uint Flags(int i) { return Modifiers[Prefix[i]]|0x4000; } // MOD_NOREPEAT
        public string Label(int i)
        {
            if (!Enabled(i)) return "快捷键已关";
            return (Prefix[i]==Single ? "" : Prefixes[Prefix[i]]+" + ")+Names[Key[i]];
        }

        public bool Valid()
        {
            for(int i=0;i<Commands.Length;i++)
            {
                if(Prefix[i]<0 || Prefix[i]>=Prefixes.Length || Key[i]<0 || Key[i]>=Names.Length) return false;
                if(Prefix[i]==Single && !SingleKeys.Contains(Names[Key[i]])) return false;
                for(int j=0;j<i;j++)
                    if(Enabled(i) && Prefix[i]==Prefix[j] && Key[i]==Key[j]) return false;
            }
            return true;
        }

        public static string PathName
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Shizhen","settings-v1.txt"); }
        }

        public static Options Read(string path)
        {
            var value=new Options();
            if (!File.Exists(path)) return value;
            if (new FileInfo(path).Length>256) throw new InvalidDataException("设置文件过大。");
            string[] lines=File.ReadAllLines(path);
            bool legacy=lines.Length==8;
            if ((!legacy && lines.Length!=Commands.Length*2+2) ||
                !Boolean.TryParse(lines[lines.Length-2],out value.Private) ||
                !Boolean.TryParse(lines[lines.Length-1],out value.StayHidden))
                throw new InvalidDataException("设置文件不完整。");
            // Upgrading an existing profile must not reserve any new system shortcuts.
            for(int i=0;i<Commands.Length;i++)
            {
                if(legacy && i>=3) { value.Prefix[i]=Off; continue; }
                if(!Int32.TryParse(lines[i*2],out value.Prefix[i]) || !Int32.TryParse(lines[i*2+1],out value.Key[i]) ||
                   (legacy && value.Prefix[i]>Off))
                    throw new InvalidDataException("快捷键格式无效。");
            }
            if (!value.Valid()) throw new InvalidDataException("快捷键无效或重复。");
            return value;
        }

        public void Write(string path)
        {
            if (!Valid()) throw new InvalidOperationException("部分快捷键相同。请更换组合。");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            Photos.WriteFile(path,stream=>{
                using(var writer=new StreamWriter(stream))
                {
                    for(int i=0;i<Commands.Length;i++) { writer.WriteLine(Prefix[i]); writer.WriteLine(Key[i]); }
                    writer.WriteLine(Private);
                    writer.WriteLine(StayHidden);
                }
            });
        }
    }

    internal sealed class OptionsWindow : Window
    {
        readonly ComboBox[] prefix=new ComboBox[Options.Commands.Length], keys=new ComboBox[Options.Commands.Length];
        readonly CheckBox privacy, tray, save;
        readonly TextBlock feedback=Ui.Label("",12,Ui.Paint("#B93332"));
        public Options Value;
        public Func<Options,string> CheckBindings;
        public bool Persist { get { return save.IsChecked==true; } }

        public OptionsWindow(Options current,bool keep)
        {
            Title="拾帧 · 快捷键和隐私"; Background=Ui.White; FontFamily=Ui.Face;
            ResizeMode=ResizeMode.NoResize; WindowStartupLocation=WindowStartupLocation.CenterOwner;
            Width=460; Height=Math.Min(550,SystemParameters.WorkArea.Height);
            var panel=new StackPanel { Margin=new Thickness(24,17,24,18),Background=Ui.White };
            Content=new ScrollViewer { VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=panel };
            var header=new DockPanel {Margin=new Thickness(0,0,0,10)};
            var reset=Ui.Command("replay","恢复五组默认按键",()=>Fill(new Options()),"默认按键",Ui.Accent,Ui.Soft);
            DockPanel.SetDock(reset,Dock.Right); header.Children.Add(reset);
            header.Children.Add(Ui.Label("全局快捷键",19,Ui.Ink,true)); panel.Children.Add(header);
            for(int n=0;n<keys.Length;n++)
            {
                int i=n;
                var caption=Ui.Label(Options.Commands[i],14,Ui.Ink,true); caption.Width=102;
                prefix[i]=Selector(Options.Prefixes,Double.NaN,caption.Text+"的修饰键");
                keys[i]=Selector(Options.Names,80,caption.Text+"的主键");
                prefix[i].SelectionChanged+=(s,e)=>{
                    var key=keys[i].SelectedItem;
                    keys[i].IsEnabled=prefix[i].SelectedIndex!=Options.Off;
                    keys[i].ItemsSource=prefix[i].SelectedIndex==Options.Single?Options.SingleKeys:Options.Names;
                    keys[i].SelectedItem=key;
                    if(keys[i].SelectedIndex<0) keys[i].SelectedIndex=0;
                    feedback.Text="";
                };
                keys[i].SelectionChanged+=(s,e)=>feedback.Text="";
                var row=new DockPanel();
                var plus=Ui.Label("+",14,Ui.Muted);
                plus.Width=34; plus.TextAlignment=TextAlignment.Center;
                DockPanel.SetDock(keys[i],Dock.Right);
                DockPanel.SetDock(plus,Dock.Right);
                row.Children.Add(caption); row.Children.Add(keys[i]); row.Children.Add(plus); row.Children.Add(prefix[i]);
                panel.Children.Add(row);
            }
            Fill(current);
            feedback.MinHeight=21; feedback.TextWrapping=TextWrapping.Wrap; panel.Children.Add(feedback);
            panel.Children.Add(Ui.Label("截图和隐私",18,Ui.Ink,true));
            tray=Choice("截图完成后留在托盘，单击托盘图标唤回",current.StayHidden);
            privacy=Choice("不保留历史图片，并清空已有记录",current.Private);
            save=Choice("记住以上设置，下次启动时沿用",keep);
            save.ToolTip="只写入快捷键和两个开关。取消勾选并应用会移除已保存的设置。";
            panel.Children.Add(tray); panel.Children.Add(privacy);
            var note=Ui.Label("同区对比需要临时保留一张基准图。清空记录不会关闭已打开的贴图，也不影响系统剪贴板。",12,Ui.Muted);
            note.TextWrapping=TextWrapping.Wrap; note.Margin=new Thickness(21,0,0,2);
            panel.Children.Add(note); panel.Children.Add(save);
            var bar=new DockPanel { Margin=new Thickness(0,12,0,0) };
            var apply=Ui.Command("accept","应用以上设置",Apply,"应用",Ui.White,Ui.Accent);
            DockPanel.SetDock(apply,Dock.Right); bar.Children.Add(apply);
            bar.Children.Add(Ui.Label("编辑时按 F1 查看工具键    ·    "+typeof(Program).Assembly.GetName().Version.ToString(3),12,Ui.Muted)); panel.Children.Add(bar);
            PreviewKeyDown+=(s,e)=>{ if(e.Key==Key.Escape && !prefix.Concat(keys).Any(b=>b.IsDropDownOpen)) Close(); };
        }

        static CheckBox Choice(string label,bool on)
        {
            return new CheckBox {Content=label,IsChecked=on,Margin=new Thickness(0,10,0,5),FontSize=13,Foreground=Ui.Ink};
        }

        static ComboBox Selector(string[] names,double width,string description)
        {
            var combo=new ComboBox {ItemsSource=names,Width=width,Padding=new Thickness(7,5,7,5),
                Margin=new Thickness(0,4,0,4),MaxDropDownHeight=310};
            System.Windows.Automation.AutomationProperties.SetName(combo,description);
            return combo;
        }

        void Fill(Options options)
        {
            for(int i=0;i<keys.Length;i++) { prefix[i].SelectedIndex=options.Prefix[i]; keys[i].SelectedItem=Options.Names[options.Key[i]]; }
        }

        void Apply()
        {
            var draft=new Options {Private=privacy.IsChecked==true,StayHidden=tray.IsChecked==true};
            for(int i=0;i<keys.Length;i++) { draft.Prefix[i]=prefix[i].SelectedIndex; draft.Key[i]=Array.IndexOf(Options.Names,(string)keys[i].SelectedItem); }
            if (!draft.Valid()) { feedback.Text="快捷键重复，请换一组再应用。"; return; }
            if(CheckBindings!=null)
            {
                feedback.Text=CheckBindings(draft);
                if(!String.IsNullOrEmpty(feedback.Text)) return;
            }
            Value=draft;
            DialogResult=true;
        }
    }
}
