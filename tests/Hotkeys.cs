using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Input;

namespace Shizhen
{
    static partial class Smoke
    {
        static void TestHotkeys()
        {
            var source=new Options {Private=true,StayHidden=true};
            int prefix,key;
            for(int mod=0;mod<Options.Prefixes.Length;mod++)
            for(int k=0;k<Options.Names.Length;k++)
            {
                var trial=source.Copy(); trial.Prefix[0]=mod; trial.Key[0]=k;
                if(mod==Options.Off || !Options.Allowed(mod,k)) continue;
                Check(Options.ParseKey(KeyInterop.KeyFromVirtualKey((int)trial.Code(0)),(ModifierKeys)(trial.Flags(0)&15),out prefix,out key)
                    && prefix==mod && key==k,"key mapping "+trial.Label(0));
            }
            foreach(Key bad in new[]{Key.F12,Key.C,Key.D3,Key.Left,Key.Enter,Key.Space,Key.NumPad3,Key.None})
                Check(!Options.ParseKey(bad,ModifierKeys.None,out prefix,out key),"reject unsafe bare key "+bad);
            Check(!Options.ParseKey(Key.F2,ModifierKeys.Windows,out prefix,out key) &&
                !Options.ParseKey(Key.F12,ModifierKeys.Control,out prefix,out key) &&
                !Options.ParseKey(Key.F4,ModifierKeys.Alt,out prefix,out key),"reserved shortcuts do not become single keys");
            foreach(Key standard in new[]{Key.C,Key.V,Key.X,Key.Z})
                Check(!Options.ParseKey(standard,ModifierKeys.Control,out prefix,out key),"clipboard and undo stay available");
            Check(Options.ParseKey(Key.Snapshot,ModifierKeys.Alt,out prefix,out key) &&
                Options.ParseKey(Key.F1,ModifierKeys.None,out prefix,out key) && prefix==Options.Single && key==0,
                "F1 and modified Print Screen accepted");
            Check(Options.PrintScreen==47 && Options.Names[11]=="A" && Options.Names[46]=="9","legacy key order");
            Check(!Options.Allowed(-1,0) && !Options.Allowed(500,0) && !Options.Allowed(0,Int32.MaxValue) &&
                !Options.Allowed(Options.Single,-1) && !Options.Allowed(Options.Single,11),"reject malformed preferences");

            // Fake registrations. Neither the desktop keyboard nor the user's settings are touched.
            var used=new Dictionary<int,long>();
            uint unavailable=0;
            var hotkeys=new Hotkeys((id,flags,code)=>{
                long chord=((long)code<<16)|(flags&15);
                if(code==unavailable || used.ContainsValue(chord)) return false;
                used.Add(id,chord);
                return true;
            },id=>Check(used.Remove(id),"release exactly one existing registration"));
            int writes=0;
            Check(hotkeys.Apply(source,delegate{},true)==-1 && used.Count==5,"initial hotkeys");
            Check(hotkeys.Command(101,112L<<16)==(int)Job.Edit && hotkeys.Command(101,(112L<<16)|6)==-1,
                "bare F1 starts the interactive editor, not direct copy or settings");
            var window=new OptionsWindow(source,false,hotkeys);
            window.SaveSettings=(o,keep)=>{ Check(o.Private && o.StayHidden,"keep privacy and tray"); writes++; };
            var menu=new System.Windows.Controls.MenuItem();
            window.PopulateKeys(menu,0,Options.Single);
            Check(menu.Items.OfType<System.Windows.Controls.MenuItem>().Any(m=>m.Header.ToString()=="F1" && m.IsChecked),
                "mouse menu shows the selected F1 key");
            window.Listen(0); window.Receive(Key.D1,ModifierKeys.Control);
            Check(window.Value.Label(0)=="Ctrl + 1","Ctrl plus digit");
            window.Listen(0); window.Receive(Key.A,ModifierKeys.Alt);
            Check(window.Value.Label(0)=="Alt + A","Alt plus letter");
            window.Listen(0); window.Receive(Key.F8,ModifierKeys.Shift);
            Check(window.Value.Label(0)=="Shift + F8","Shift plus function key");
            window.Listen(0); window.Receive(Key.NumPad3,ModifierKeys.Control|ModifierKeys.Shift|ModifierKeys.Alt);
            Check(window.Value.Label(0)=="Ctrl + Alt + Shift + NumPad3","all modifiers plus keypad");
            window.Listen(0); window.Receive(Key.OemQuestion,ModifierKeys.Control);
            Check(window.Value.Label(0)=="Ctrl + /","punctuation is assignable with a modifier");
            window.Listen(0); window.Receive(Key.Multiply,ModifierKeys.Alt);
            Check(window.Value.Label(0)=="Alt + NumPad *","keypad operations remain distinct");
            window.Listen(0); window.Receive(Key.F24,ModifierKeys.None);
            Check(window.Value.Label(0)=="F24","extended function keys can be used alone");
            window.Listen(0); window.Receive(Key.F1,ModifierKeys.None);
            window.Listen(0); window.Receive(Key.A,ModifierKeys.None);
            Check(window.Value.Code(0)==112 && !window.TryApply(true) && writes==0,"reject unmodified letters without saving");
            window.Receive(Key.Escape,ModifierKeys.None);
            window.Listen(0); window.Receive(Key.Snapshot,ModifierKeys.None);
            Check(window.Value.Code(0)==0x2c && source.Code(0)==112 && used.Count==5,"draft is isolated, probe released");
            window.Listen(1); window.Receive(Key.F2,ModifierKeys.None);
            window.Listen(2); window.RecordExisting(Options.Single,1);
            Check(window.Message.Contains("快取复制") && window.Message.Contains("Enter") &&
                !window.TryApply(true) && writes==0,"identify duplicate before apply");
            window.Receive(Key.Enter,ModifierKeys.None);
            Check(window.Value.Label(1)==source.Label(2) && window.Value.Label(2)=="F2" && writes==0,
                "keyboard-only swap changes the draft, never saves it");
            window.Toggle(0);
            window.Assign(0,Options.Single,1);
            window.Swap();
            Check(window.Value.Label(0)=="F2" && !window.Value.Enabled(2),"move shortcut into disabled row");
            window.Toggle(2); window.Swap();
            window.Assign(0,Options.Single,Options.PrintScreen);
            Check(window.Value.Label(0)=="Print Screen" && window.Value.Label(2)=="F2","undo move and re-enable");
            window.Listen(4); window.Receive(Key.Delete,ModifierKeys.None);
            Check(!window.Value.Enabled(4),"delete to disable");
            window.Toggle(4);
            Check(window.Value.Label(4)==source.Label(4),"restore disabled key");
            unavailable=0x2c;
            Check(!window.TryApply(true) && writes==0 && used.Count==5 && window.Message.Contains("Windows"),
                "lost Print Screen race leaves working bindings and preferences");
            unavailable=0;
            window.Receive(Key.Snapshot,ModifierKeys.None);
            window.SaveSettings=(o,keep)=>{throw new IOException("disk full");};
            Check(!window.TryApply(true) && window.Message.Contains("disk full") && used.Count==5 &&
                hotkeys.Command(101,112L<<16)==0,"rollback new reservations on write failure");
            window.SaveSettings=(o,keep)=>{ Check(keep && o.Private && o.StayHidden,"explicit opt-in"); writes++; };
            Check(window.TryApply(true) && writes==1 && used.Count==5 && window.Persist,"commit once");
            int print=used.First(kv=>kv.Value==(0x2cL<<16)).Key;
            Check(hotkeys.Command(print,0x2cL<<16)==0 && hotkeys.Command(print,(0x2cL<<16)|0x4000)==0 &&
                hotkeys.Command(print,112L<<16)==-1 && hotkeys.Command(101,112L<<16)==-1 &&
                hotkeys.Command(190,0x2cL<<16)==-1 && hotkeys.Command(0,0)==-1,"only current messages trigger jobs");
            Check(hotkeys.Command(103,(114L<<16)|6)==1,"retained shortcut dispatches to swapped command");
            hotkeys.Close();
            Check(used.Count==0,"closing releases keys");
            unavailable=0x2c;
            hotkeys.Apply(window.Value,delegate{},true);
            Check(!hotkeys.Bound(0) && used.Count==4,"startup tolerates unavailable Print Screen");
            var fix=new OptionsWindow(window.Value,true,hotkeys);
            fix.SaveSettings=(o,keep)=>Check(!keep,"session-only settings");
            Check(fix.Message.Contains("Print Screen"),"show startup conflict");
            fix.Assign(0,Options.Single,7);
            Check(fix.TryApply(false) && !fix.Persist && used.Count==5,"switch to a free function key");
            hotkeys.Close();
            unavailable=112;
            hotkeys.Apply(source,delegate{},true);
            Check(!hotkeys.Bound(0) && used.Count==4,"F1 conflict preserves all other shortcuts");
            var conflict=new OptionsWindow(source,false,hotkeys);
            Check(conflict.Message.Contains("F1") && conflict.Message.Contains("释放"),"F1 conflict is actionable");
            conflict.SaveSettings=(o,keep)=>writes++;
            conflict.Assign(1,Options.Single,1);
            Check(conflict.TryApply(true) && writes==2 && !hotkeys.Bound(0) && hotkeys.Bound(1) &&
                hotkeys.Command(used.Single(e=>e.Value==(113L<<16)).Key,113L<<16)==1,
                "an unchanged startup conflict does not prevent setting another key");
            unavailable=0;
            hotkeys.Apply(conflict.Value,delegate{},true);
            Check(hotkeys.Bound(0) && used.Count==5 && hotkeys.Command(used.Single(e=>e.Value==(112L<<16)).Key,112L<<16)==0,
                "retry recovers F1 without restarting or duplicating bindings");
            hotkeys.Close();
        }
    }
}
