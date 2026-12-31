using System;
using System.IO;
using System.Linq;
using System.Windows.Input;
using InputKey=System.Windows.Input.Key;

namespace Shizhen
{
    internal sealed class Options
    {
        // The order is shared with Job, hotkey ids and saved settings.
        public static readonly string[] Commands={"截取屏幕","快取复制","同区对比","录屏 / GIF","长截图"};
        public const int Off=3, Single=4;
        public static readonly string[] Prefixes={"Ctrl + Shift","Ctrl + Alt","Alt + Shift","关闭","单键","Ctrl","Alt","Shift","Ctrl + Alt + Shift"};
        static readonly uint[] Modifiers={6,3,5,0,0,2,1,4,7};
        static readonly InputKey[] Symbols={InputKey.Oem3,InputKey.OemMinus,InputKey.OemPlus,InputKey.Oem4,
            InputKey.Oem6,InputKey.Oem5,InputKey.Oem1,InputKey.Oem7,InputKey.OemComma,InputKey.OemPeriod,InputKey.Oem2};
        // Persisted indices are append-only, including those of disabled bindings.
        static readonly InputKey[] Inputs=Enumerable.Range((int)InputKey.F1,11).Select(k=>(InputKey)k)
            .Concat(Enumerable.Range((int)InputKey.A,26).Select(k=>(InputKey)k))
            .Concat(Enumerable.Range((int)InputKey.D0,10).Select(k=>(InputKey)k))
            .Concat(new[]{InputKey.Snapshot,InputKey.Insert,InputKey.Pause,InputKey.Scroll})
            .Concat(Enumerable.Range((int)InputKey.F13,12).Select(k=>(InputKey)k))
            .Concat(Enumerable.Range((int)InputKey.NumPad0,10).Select(k=>(InputKey)k))
            .Concat(new[]{InputKey.Home,InputKey.End,InputKey.PageUp,InputKey.PageDown,
                InputKey.Left,InputKey.Right,InputKey.Up,InputKey.Down,InputKey.Space,
                InputKey.Add,InputKey.Subtract,InputKey.Multiply,InputKey.Divide,InputKey.Decimal}).Concat(Symbols).ToArray();
        public static readonly int PrintScreen=Array.IndexOf(Inputs,InputKey.Snapshot);
        public static readonly string[] Names=Inputs.Select(Name).ToArray();
        public readonly int[] Prefix={Single,0,0,0,0}, Key=Enumerable.Range(0,Commands.Length).ToArray();
        public bool Private, StayHidden;

        static string Name(InputKey key)
        {
            if(key>=InputKey.D0 && key<=InputKey.D9) return ((int)key-(int)InputKey.D0).ToString();
            if(key==InputKey.Snapshot) return "Print Screen";
            if(key==InputKey.Scroll) return "Scroll Lock";
            if(key==InputKey.PageUp) return "Page Up";
            if(key==InputKey.PageDown) return "Page Down";
            if(key==InputKey.Add) return "NumPad +";
            if(key==InputKey.Subtract) return "NumPad -";
            if(key==InputKey.Multiply) return "NumPad *";
            if(key==InputKey.Divide) return "NumPad /";
            if(key==InputKey.Decimal) return "NumPad .";
            int symbol=Array.IndexOf(Symbols,key);
            if(symbol>=0) return "`-=[]\\;',./"[symbol].ToString();
            return key.ToString();
        }
        public static bool ExtendedFunction(int key) { return Inputs[key]>=InputKey.F13 && Inputs[key]<=InputKey.F24; }
        public uint Code(int i) { return (uint)KeyInterop.VirtualKeyFromKey(Inputs[Key[i]]); }
        public bool Enabled(int i) { return Prefix[i]!=Off; }
        public uint Flags(int i) { return Modifiers[Prefix[i]]|0x4000; } // MOD_NOREPEAT
        public string Label(int i)
        {
            if (!Enabled(i)) return "快捷键已关";
            return (Prefix[i]==Single ? "" : Prefixes[Prefix[i]]+" + ")+Names[Key[i]];
        }

        public Options Copy()
        {
            var copy=new Options {Private=Private,StayHidden=StayHidden};
            Prefix.CopyTo(copy.Prefix,0);
            Key.CopyTo(copy.Key,0);
            return copy;
        }

        public static bool Allowed(int prefix,int key)
        {
            if(prefix<0 || prefix>=Prefixes.Length || key<0 || key>=Names.Length) return false;
            if(prefix==Off) return true;
            var input=Inputs[key];
            if(prefix==Single) return input>=InputKey.F1 && input<=InputKey.F24 ||
                input==InputKey.Snapshot || input==InputKey.Insert || input==InputKey.Pause || input==InputKey.Scroll;
            // Global bindings consume these even in the target app and during editing.
            if(Modifiers[prefix]==(uint)ModifierKeys.Control &&
                (input==InputKey.C || input==InputKey.V || input==InputKey.X || input==InputKey.Z)) return false;
            return Modifiers[prefix]!=(uint)ModifierKeys.Alt || input!=InputKey.F4;
        }

        public static bool ParseKey(InputKey input,ModifierKeys modifiers,out int prefix,out int key)
        {
            prefix=modifiers==ModifierKeys.None?Single:Array.IndexOf(Modifiers,(uint)modifiers);
            key=Array.IndexOf(Inputs,input);
            return Allowed(prefix,key);
        }

        public int Find(int prefix,int key)
        {
            for(int i=0;i<Commands.Length;i++)
                if(Enabled(i) && Prefix[i]==prefix && Key[i]==key) return i;
            return -1;
        }

        public bool Valid()
        {
            for(int i=0;i<Commands.Length;i++)
            {
                if(!Allowed(Prefix[i],Key[i]) || Enabled(i) && Find(Prefix[i],Key[i])!=i) return false;
            }
            return true;
        }

        internal static string SettingsFile(string profile,string appFolder)
        {
            const string name=@"Shizhen\settings-v1.txt";
            // Older login sessions could resolve LocalApplicationData to an empty path.
            // Only accept an existing fallback next to the executable, never the caller's working directory.
            string portable=Path.Combine(appFolder,name);
            if(!Path.IsPathRooted(profile)) return portable;
            string normal=Path.Combine(profile,name);
            return !File.Exists(normal) && File.Exists(portable) ? portable : normal;
        }

        public static Options Read(string path)
        {
            var value=new Options();
            if (!File.Exists(path)) return value;
            if (new FileInfo(path).Length>256) throw new InvalidDataException("设置文件过大。");
            string[] lines=File.ReadAllLines(path);
            bool legacy=lines.Length==8;
            bool current=lines.Length==Commands.Length*2+3 && lines[0]=="Shizhen 2";
            if ((!legacy && !current && lines.Length!=Commands.Length*2+2) ||
                !Boolean.TryParse(lines[lines.Length-2],out value.Private) ||
                !Boolean.TryParse(lines[lines.Length-1],out value.StayHidden))
                throw new InvalidDataException("设置文件不完整。");
            for(int i=0;i<Commands.Length;i++)
            {
                if(legacy && i>=3) { value.Prefix[i]=Off; continue; }
                int index=i*2+(current?1:0);
                if(!Int32.TryParse(lines[index],out value.Prefix[i]) || !Int32.TryParse(lines[index+1],out value.Key[i]) ||
                   (legacy && (value.Prefix[i]>Off || value.Key[i]>=PrintScreen)) ||
                   (!current && (value.Prefix[i]>Single || value.Key[i]>PrintScreen ||
                    value.Prefix[i]==Single && value.Key[i]==0 || value.Prefix[i]<Off && value.Key[i]==PrintScreen)))
                    throw new InvalidDataException("快捷键格式无效。");
            }
            if (!value.Valid()) throw new InvalidDataException("快捷键无效或重复。");
            // The old format could never assign bare F1. Do not change a disabled action.
            if(!current && value.Enabled(0)) { value.Prefix[0]=Single; value.Key[0]=0; }
            return value;
        }

        public void Write(string path)
        {
            if (!Valid()) throw new InvalidOperationException("部分快捷键相同。请更换组合。");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            Photos.WriteFile(path,stream=>{
                using(var writer=new StreamWriter(stream))
                {
                    writer.WriteLine("Shizhen 2");
                    for(int i=0;i<Commands.Length;i++) { writer.WriteLine(Prefix[i]); writer.WriteLine(Key[i]); }
                    writer.WriteLine(Private);
                    writer.WriteLine(StayHidden);
                }
            });
        }
    }

}
