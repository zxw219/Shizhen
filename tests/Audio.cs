using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Shizhen
{
    internal sealed partial class SoundMix
    {
        // Even a full recording test cannot read a real microphone or loopback device.
        partial void LimitTestDevices(ref Sound sources) { sources=Sound.None; }
    }

    static partial class Smoke
    {
        static readonly AudioDevice[] speakers={new AudioDevice("play-id","桌面扬声器",true),new AudioDevice("headset","USB 耳机",false)};
        static readonly AudioDevice[] inputs={new AudioDevice("mic-id","USB 麦克风",true),new AudioDevice("array","阵列麦克风",false)};
        static readonly AudioDevice[] muted=new AudioDevice[0];
        static readonly EncoderInfo features=new EncoderInfo("fixture"," V....D libx264\n A....D aac\n V....D gif","Muxer mp4 hybrid_fragmented");

        static void TestAudioSetup()
        {
            var area=new Rect(0,0,640,480);
            var gifOnly=new EncoderInfo("fixture"," V..... libx264rgb\n V....D gif","Muxer mp4");
            var gif=new RecordDialog(area,speakers,inputs,gifOnly);
            Check(!gifOnly.Mp4 && !gif.mp4.IsEnabled && gif.gif.IsChecked==true && gif.Sources==Sound.None &&
                !gif.test.IsEnabled,"GIF fallback does not mistake libx264rgb for libx264 or open audio");
            gif.Close();
            var noAac=new EncoderInfo("fixture"," V..... libx264\n A....D aac_mf","Muxer mp4");
            var silent=new RecordDialog(area,speakers,inputs,noAac);
            Check(silent.mp4.IsEnabled && !silent.gif.IsEnabled && !silent.speaker.IsEnabled && !silent.mic.IsEnabled &&
                silent.Sources==Sound.None && !silent.test.IsEnabled,"MP4 without an AAC encoder is visibly silent");
            silent.Close();
            var nvenc=new EncoderInfo("fixture"," V..... libx264\n V....D h264_nvenc\n A....D aac","Muxer mp4");
            var fast=new RecordDialog(new Rect(0,0,3840,2160),speakers,inputs,nvenc);
            Check(fast.hardware.IsChecked==true && fast.hardware.IsEnabled && fast.Rate==24,
                "4K requests a hardware check and keeps the conservative frame rate");
            fast.Close();
            int refused=0;
            try { noAac.Check(false,true); } catch(InvalidOperationException) { refused++; }
            try { noAac.Check(true,false); } catch(InvalidOperationException) { refused++; }
            try { gifOnly.Check(false,false); } catch(InvalidOperationException) { refused++; }
            string original=Environment.GetEnvironmentVariable("PATH");
            try
            {
                Environment.SetEnvironmentVariable("PATH",".;relative;invalid:;\\\\host\\share");
                try { EncoderInfo.Get(); } catch(InvalidOperationException) { refused++; }
            }
            finally { Environment.SetEnvironmentVariable("PATH",original); }
            Check(refused==4,"preflight rejects absent tools and unsupported encoders");
            bool started=false;
            var options=new Recording { Sources=Sound.Microphone|Sound.System,MicrophoneId="test-in",PlaybackId="test-out" };
            using(var probe=new SoundMix(block=>started=true,options)) probe.Open(true);
            Check(!started && options.MicrophoneId=="test-in" && options.PlaybackId=="test-out","paused device check produces no audio");
            var noDefault=new RecordDialog(area,new[]{speakers[1]},new[]{inputs[1]},features);
            Check(noDefault.Sources==Sound.None && !noDefault.test.IsEnabled,"never auto-enable a non-default endpoint");
            noDefault.Close();
            using(var stop=new System.Threading.CancellationTokenSource())
            {
                var config=new Recording { Sources=Sound.Microphone };
                stop.Cancel();
                bool cancelled=false;
                try { SoundTrial.Record(config,stop.Token,delegate{}); } catch(OperationCanceledException) { cancelled=true; }
                Check(cancelled,"cancelled sound trial opens nothing");
                config.SetGain(Sound.Microphone,0);
                bool silentTrial=false;
                try { SoundTrial.Record(config,System.Threading.CancellationToken.None,delegate{}); }
                catch(InvalidOperationException) { silentTrial=true; }
                Check(silentTrial,"zero gain is never recorded for a sound test");
            }
        }

        static void TestPlanar()
        {
            // The unused BGRX byte is deliberately different in every pixel.
            int[] colors={0,0xFFFFFF,0xFF0000,0x00FF00,0x0000FF,0x808080};
            byte[] pixels=new byte[12*2*4],yuv=new byte[36];
            for(int i=0;i<24;i++)
            {
                int rgb=colors[(i%12)/2];
                pixels[4*i]=(byte)rgb; pixels[4*i+1]=(byte)(rgb>>8);
                pixels[4*i+2]=(byte)(rgb>>16); pixels[4*i+3]=(byte)i;
            }
            AviFeed.ToI420(pixels,yuv,12,2);
            Check(yuv.Take(12).SequenceEqual(new byte[]{16,16,235,235,82,82,144,144,41,41,126,126}) &&
                yuv.Take(12).SequenceEqual(yuv.Skip(12).Take(12)),"I420 black/white and color luma");
            Check(yuv.Skip(24).SequenceEqual(new byte[]{128,128,90,54,240,128,128,128,240,34,110,128}),
                "I420 U then V, each covering two rows");
            bool refused=false;
            try { AviFeed.ToI420(pixels,yuv,3,8); } catch(ArgumentException) { refused=true; }
            Check(refused,"odd input needs the original padded path");
            using(var packet=new MemoryStream())
            using(var writer=new BinaryWriter(packet))
            {
                AviFeed.Header(writer,3840,2160,60,false,true);
                var bytes=packet.ToArray();
                Check(packet.Length==224 && BitConverter.ToInt32(bytes,180)==2160 &&
                    BitConverter.ToInt32(bytes,188)==0x30323449 && BitConverter.ToInt32(bytes,192)==12441600,
                    "one 4K I420 stream with exactly 12 bits per pixel");
            }
        }

        static void TestAudio()
        {
            TestPlanar();
            TestAudioSetup();
            AudioInput.CheckPackets(Check);
            if (Array.IndexOf(Environment.GetCommandLineArgs(),"--audio-config")>=0)
            {
                Task.Run(()=>{
                    foreach(var source in new[]{Sound.System,Sound.Microphone})
                    {
                        if(!AudioInput.Available(source)) { Console.WriteLine("No default endpoint: "+source); continue; }
                        // Configure and release shared mode without Start or any packet access.
                        using(var device=new AudioInput(source))
                            Console.WriteLine("WASAPI initialized and released without starting: "+source);
                    }
                }).GetAwaiter().GetResult();
            }

            using(var packet=new MemoryStream())
            using(var writer=new BinaryWriter(packet))
            {
                AviFeed.Header(writer,321,181,24);
                Check(packet.Length==324,"two AVI streams have fixed 324-byte header");
                AviFeed.Chunk(writer,true,321*181*4);
                AviFeed.Chunk(writer,false,3840);
                var bytes=packet.ToArray();
                Check(BitConverter.ToInt32(bytes,176)==321 && BitConverter.ToInt32(bytes,180)==-181,"top-down bitmap orientation");
                Check(BitConverter.ToInt32(bytes,300)==48000 && BitConverter.ToInt16(bytes,298)==2,"PCM header");
                Check(System.Text.Encoding.ASCII.GetString(bytes,320,8)=="movi00db" &&
                    BitConverter.ToInt32(bytes,328)==321*181*4 && System.Text.Encoding.ASCII.GetString(bytes,332,4)=="01wb","AVI packet framing");
            }
            Check(SoundMix.Mix(32000,900)==32767 && SoundMix.Mix(-30000,-4000)==-32768,"stereo sums saturate without overflow");
            Check(SoundMix.Mix(-1,1)==0 && SoundMix.Mix(-32768,0)==-32768,"single input preserved");
            using(var sink=new MemoryStream())
            using(var mix=new SoundMix(bytes=>sink.Write(bytes,0,bytes.Length)))
            {
                const int capacity=SoundMix.Rate*2;
                mix.Put(Sound.System,new short[]{15,18,20,22},2,2);
                mix.Put(Sound.Microphone,new short[]{10,-10,1,-1},2,3);
                mix.Flush(4);
                Check(sink.Length==0,"wait for device timestamp alignment");
                mix.Flush(6,true);
                short[] expected={0,0,0,0,15,18,30,12,1,-1,0,0};
                var actual=new short[expected.Length];
                Buffer.BlockCopy(sink.ToArray(),0,actual,0,expected.Length*2);
                Check(actual.SequenceEqual(expected),"overlap aligned, stereo channel order, gaps silent");
                Check(mix.Peak(Sound.System)==22 && mix.Peak(Sound.System)==0 && mix.Peak(Sound.Microphone)==10,"independent level meters");
                mix.Put(Sound.Microphone,new short[]{15,18,99,100},2,7,8,true);
                mix.Flush(9,true);
                Check(BitConverter.ToInt16(sink.GetBuffer(),7*4)==0 && BitConverter.ToInt16(sink.GetBuffer(),8*4)==99,"no samples from before resume");
                mix.Put(Sound.System,new short[]{31,33,37,39},2,capacity-1);
                mix.Flush(capacity+1,true);
                Check(sink.Length==4*(capacity+1) && BitConverter.ToInt16(sink.GetBuffer(),capacity*4+2)==39,"wrap across ring boundary");
                mix.Flush(capacity+300,true);
                Check(sink.GetBuffer().Skip((capacity+1)*4).Take(299*4).All(v=>v==0),"idle loopback cannot replay old data");
                mix.Put(Sound.System,new short[]{5,6,7,8},2,capacity+300);
                mix.Put(Sound.System,new short[]{9,10},1,capacity+305);
                mix.Flush(capacity+304,true);
                Check(BitConverter.ToInt16(sink.GetBuffer(),(capacity+302)*4)==9,"ignore tiny packet jitter");
                mix.Put(Sound.System,new short[]{1,1,2,2,3,3},3,capacity+304,0,true);
                mix.Put(Sound.Microphone,new short[]{5,5,6,6,7,7},3,capacity+304,0,true);
                mix.Cut(Sound.Microphone,capacity+305);
                mix.Flush(capacity+307,true);
                Check(BitConverter.ToInt16(sink.GetBuffer(),(capacity+304)*4)==6 &&
                    BitConverter.ToInt16(sink.GetBuffer(),(capacity+305)*4)==2,"muting trims only the selected input at the boundary");
            }

            var options=new RecordDialog(new Rect(0,0,1080,720),speakers,inputs,features);
            var sys=options.speaker;
            var mic=options.mic;
            Check(options.Rate==30 && options.Settings.Gain(Sound.System)==100 && options.penKey.IsChecked==false,"balanced recording defaults");
            Check(options.halo.IsChecked==false,"presentation halo opt-in");
            options.cursor.IsChecked=false;
            Check(!options.halo.IsEnabled,"no halo when pointer is hidden");
            options.cursor.IsChecked=true;
            options.rate.SelectedItem=60;
            Check(options.Rate==60,"high rate selected");
            Check(options.Sources==Sound.System && options.Pointer,"speaker default, microphone opt-in");
            Check(options.test.IsEnabled && !options.replay.IsEnabled && !options.inputList.IsEnabled &&
                options.Settings.PlaybackId=="play-id","read-only endpoint selection with no pre-recorded sound");
            mic.IsChecked=true; mic.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            options.playbackList.SelectedIndex=1; options.inputList.SelectedIndex=1;
            Check(options.inputList.IsEnabled && options.Settings.MicrophoneId=="array" && options.Settings.PlaybackId=="headset",
                "both device choices stick to endpoint IDs");
            Check(options.Sources==(Sound.System|Sound.Microphone),"both inputs");
            options.gif.IsChecked=true;
            Check(options.Rate==12,"GIF has a fixed rate");
            Check(!sys.IsEnabled && !mic.IsEnabled && options.Sources==Sound.None && options.Destination.EndsWith(".gif"),"GIF never opens a sound device");
            options.mp4.IsChecked=true; sys.IsChecked=false;
            Check(options.Rate==60,"MP4 rate survives format toggle");
            Check(options.Sources==Sound.Microphone && options.Destination.EndsWith(".mp4"),"microphone-only path");
            mic.IsChecked=false;
            Check(options.Sources==Sound.None,"silent MP4");
            var unavailable=new RecordDialog(new Rect(0,0,640,480),muted,muted,features);
            Check(unavailable.Sources==Sound.None,"no endpoint fallback");
            var large=new RecordDialog(new Rect(0,0,3840,2160),speakers,inputs,features);
            Check(large.Rate==24 && large.Sources==Sound.System,"large frame conservative default");
            large.Close();
            var settings=new Recording { Path="example.mp4",Sources=Sound.System|Sound.Microphone,Rate=60 };
            var strip=new CaptureStrip(new Rect(0,0,600,400),settings);
            strip.tools.ShowMixer(true);
            Check(strip.tools.Mixing && strip.Height==101,"inline mixer expands without popups");
            var output=(StackPanel)((StackPanel)strip.tools.Mixer.Children[0]).Children[2];
            var input=(StackPanel)((StackPanel)strip.tools.Mixer.Children[2]).Children[2];
            ((Slider)output.Children[0]).Value=50; ((Slider)input.Children[0]).Value=150;
            Check(settings.Gain(Sound.System)==50 && settings.Gain(Sound.Microphone)==150,"sliders independently control gains");
            var gain=(Slider)output.Children[0];
            gain.Measure(new Size(114,32)); gain.Arrange(new Rect(0,0,114,32));
            var track=(System.Windows.Controls.Primitives.Track)gain.Template.FindName("PART_Track",gain);
            Check(track!=null && track.Value==50 && track.Maximum==150 && track.Thumb.ActualWidth>0,"volume track follows value");
            using(var sink=new MemoryStream())
            using(var mix=new SoundMix(bytes=>sink.Write(bytes,0,bytes.Length),settings))
            {
                mix.Put(Sound.System,new short[]{200,200,-30000,30000,30000,-30000},3,0);
                mix.Put(Sound.Microphone,new short[]{100,-100,30000,-30000,30000,-30000},3,0);
                mix.Flush(3,true);
                var actual=new short[6];
                Buffer.BlockCopy(sink.ToArray(),0,actual,0,12);
                Check(actual.SequenceEqual(new short[]{250,-50,30000,-30000,32767,-32768}),"gain before sum, clip only final output");
                Check(mix.Peak(Sound.Microphone)==32768 && mix.Peak(Sound.System)==15000,"gain-aware bounded meters");
                ((Slider)input.Children[0]).Value=0;
                ((Button)output.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                mix.Put(Sound.Microphone,new short[]{100,-100},1,3);
                mix.Put(Sound.System,new short[]{71,-47},1,3);
                mix.Flush(4,true);
                Check(BitConverter.ToInt16(sink.GetBuffer(),12)==71 && BitConverter.ToInt16(sink.GetBuffer(),14)==-47,"live gain change and reset");
            }
            // The 100 ms alignment buffer must not reveal or rescale earlier packets on unmute.
            using(var sink=new MemoryStream())
            using(var mix=new SoundMix(bytes=>sink.Write(bytes,0,bytes.Length),settings))
            {
                settings.SetGain(Sound.System,0);
                mix.Put(Sound.System,new short[]{19000,-19000},1,0);
                settings.SetGain(Sound.System,100);
                mix.Put(Sound.System,new short[]{1700,-1700},1,1);
                settings.SetGain(Sound.System,150);
                mix.Put(Sound.System,new short[]{1000,-1000,2000,-2000},2,2);
                mix.Put(Sound.System,null,1,3,0,true);
                settings.SetGain(Sound.System,100);
                mix.Flush(4,true);
                var actual=new short[8];
                Buffer.BlockCopy(sink.ToArray(),0,actual,0,16);
                Check(actual.SequenceEqual(new short[]{0,0,1700,-1700,1500,-1500,0,0}),"packet gains survive unmute and silent packets replace stale samples");
            }
            bool refused=false;
            try { settings.SetGain(Sound.System,151); } catch(ArgumentOutOfRangeException) { refused=true; }
            Check(refused && settings.Gain(Sound.System)==100,"invalid gain rejected");
            strip.tools.Levels(null,false);
            var microphone=(Button)strip.tools.Actions.Children[1];
            Check(((string)microphone.ToolTip).Contains("音量为零") && input.IsEnabled,"zero volume is distinct from mute");
            settings.SetGain(Sound.Microphone,100);
            strip.tools.Levels(null,false);
            Check(((string)microphone.ToolTip).Contains("点击静音"),"restoring the gain updates the compact meter");
            strip.tools.ShowMixer(false);
            var speaker=(Button)strip.tools.Actions.Children[0];
            int beforeMute=settings.Breaks(Sound.System);
            speaker.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(settings.Sources==(Sound.System|Sound.Microphone) && settings.Active==Sound.Microphone,"mute during countdown keeps selected sources");
            Check(((string)speaker.ToolTip).Contains("恢复") && !output.IsEnabled,"mute feedback before first meter tick");
            speaker.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(settings.Active==settings.Sources,"unmute system while preserving microphone");
            using(var sink=new MemoryStream())
            using(var mix=new SoundMix(bytes=>sink.Write(bytes,0,bytes.Length),settings))
            {
                var sample=new short[]{410,410};
                mix.Put(Sound.System,sample,1,0,breaks:beforeMute);
                mix.Put(Sound.Microphone,sample,1,1,breaks:settings.Breaks(Sound.Microphone));
                int current=settings.Breaks(Sound.System);
                mix.Put(Sound.System,sample,1,2,breaks:current);
                settings.SetGain(Sound.System,0);
                Check(settings.Audible==Sound.Microphone && settings.Active==settings.Sources,"zero stops that source without changing checkboxes");
                settings.SetGain(Sound.System,100);
                mix.Put(Sound.System,sample,1,3,breaks:current);
                mix.Flush(4,true);
                var actual=new short[8];
                Buffer.BlockCopy(sink.ToArray(),0,actual,0,16);
                Check(actual.SequenceEqual(new short[]{0,0,410,410,410,410,0,0}),"quick mute and zero discard queued packets from only the interrupted source");
            }
            strip.tools.ShowPalette(true);
            Check(strip.tools.KeyPressed(Key.T,ModifierKeys.None) && strip.tools.Writing,"live text controls open");
            strip.tools.Note.Text="步骤一";
            var canvas=strip.tools.Ink.Canvas;
            canvas.PointerDown(new Point(120,70),MouseButton.Left,1,false);
            Check(canvas.Current.Items.Count==1 && canvas.Current.Items[0].Text=="步骤一" && canvas.Tool==Tool.Pen &&
                !strip.tools.Writing && strip.tools.Note.Text=="" && strip.tools.Ink.Frame!=null,"place live label and return to pen");
            strip.tools.KeyPressed(Key.V,ModifierKeys.None);
            canvas.PointerDown(new Point(132,82),MouseButton.Left,2,false);
            Check(strip.tools.Revising && strip.tools.Writing && strip.tools.Note.Text=="步骤一","double click edits existing live text");
            strip.tools.Note.Text="第一步";
            strip.tools.UpdateText();
            Check(!strip.tools.Revising && !strip.tools.Writing && canvas.Current.Items.Count==1 &&
                canvas.Current.Items[0].Text=="第一步","edit replaces the correct label without leaving a duplicate");
            strip.tools.KeyPressed(Key.Z,ModifierKeys.Control);
            Check(canvas.Current.Items[0].Text=="步骤一","undo text revision");
            canvas.PointerDown(new Point(132,82),MouseButton.Left,2,false);
            strip.tools.Note.Text="不保留草稿";
            strip.tools.KeyPressed(Key.Escape,ModifierKeys.None);
            Check(!strip.tools.Writing && strip.tools.Note.Text=="" && canvas.Current.Items[0].Text=="步骤一","escape cancels a correction");
            strip.tools.KeyPressed(Key.T,ModifierKeys.None);
            strip.tools.Note.Text="discard";
            Check(strip.tools.KeyPressed(Key.Escape,ModifierKeys.None) && strip.tools.Note.Text=="" && strip.tools.Painting &&
                canvas.Current.Items.Count==1,"escape cancels the note only");
            strip.tools.KeyPressed(Key.S,ModifierKeys.None);
            Draw(canvas,new Point(12,28),new Point(160,28));
            Check(canvas.Current.Items[1].Tool==Tool.Line,"straight line in recording");
            strip.tools.KeyPressed(Key.Z,ModifierKeys.Control);
            Check(canvas.Current.Items.Count==1,"undo live line");
            strip.tools.KeyPressed(Key.E,ModifierKeys.None);
            Draw(canvas,new Point(128,78),new Point(134,80));
            Check(canvas.Current.Items.Count==0 && strip.tools.Ink.Frame==null,"erase live label");
            using(var bitmap=new System.Drawing.Bitmap(70,70))
            using(var surface=System.Drawing.Graphics.FromImage(bitmap))
            {
                surface.Clear(System.Drawing.Color.Black);
                FrameGrabber.DrawHalo(surface,35,35);
                surface.Flush();
                var tint=bitmap.GetPixel(35,35);
                Check(tint.R>50 && tint.R>tint.B && bitmap.GetPixel(0,0).R==0,"cursor halo affects only a local circle");
                FrameGrabber.DrawHalo(surface,0,0);
                surface.Flush();
                Check(bitmap.GetPixel(0,5).R>50 && bitmap.GetPixel(65,65).R==0,"halo clipped at selection edge");
            }
            options.Close(); unavailable.Close(); strip.Close();
        }

        static Page PreparedInk()
        {
            var page=new Page(new Rect(200,100,320,180));
            page.Items.Add(new Mark(Tool.Line,new[]{new Point(224,142),new Point(390,142)},Colors.Red,7));
            page.Items.Add(new Mark(Tool.Cover,new[]{new Point(260,210),new Point(320,260)},Colors.Black,2));
            page.Items.Add(new Mark(Tool.Mosaic,new[]{new Point(374,210),new Point(434,260)},Colors.Black,4));
            return page;
        }

        static void TestPreparedInk()
        {
            var page=PreparedInk();
            var settings=new Recording(page) {Path="synthetic.mp4"};
            Check(settings.Masks.Length==2 && settings.Masks[0]==new Rect(60,110,60,50) &&
                settings.Masks[1]==new Rect(174,110,60,50),"mosaic and cover become fixed local shields");
            Check(settings.InitialMarks.Length==1 && settings.InitialMarks[0].Points[0]==new Point(24,42),
                "translate opening marks once");
            var region=new Rect(-652,124,320,180);
            var strip=new CaptureStrip(region,settings);
            var ink=strip.tools.Ink;
            var b=ink.Canvas;
            b.Measure(region.Size); b.Arrange(new Rect(region.Size)); b.UpdateLayout();
            var frame=new byte[320*180*4];
            ink.Frame.Blend(frame);
            Check(frame[4*(42*320+110)+2]==255 && b.Masks.Length==2,"first frame contains the opening mark");
            strip.tools.ShowPalette(true);
            Check(strip.tools.KeyPressed(Key.V,ModifierKeys.None),"recording selection mode");
            Draw(b,new Point(110,42),new Point(110,42));
            var selected=new byte[frame.Length];
            ink.Frame.Blend(selected);
            Check(b.Active==0 && selected.SequenceEqual(frame),"selection handles never enter the encoded frame");
            Draw(b,new Point(110,42),new Point(122,55));
            Check(b.Current.Items[0].Points[0]==new Point(36,55),"live move");
            Draw(b,new Point(36,55),new Point(22,17));
            Check(b.Current.Items[0].Points[0]==new Point(22,17),"live endpoint reshape");
            strip.tools.KeyPressed(Key.Down,ModifierKeys.Shift);
            Check(b.Current.Items[0].Points[0]==new Point(22,27),"live nudge");
            strip.tools.KeyPressed(Key.D,ModifierKeys.Control);
            Check(b.Active==1 && b.Current.Items.Count==2,"duplicate live mark");
            strip.tools.KeyPressed(Key.Delete,ModifierKeys.None);
            Check(b.Current.Items.Count==1,"delete live selection only");
            Draw(b,new Point(0,179),new Point(210,65));
            Check(b.Current.Frame==new Rect(region.Size) && b.Active<0,"edge cannot resize recording");
            b.ClearMarks();
            Check(ink.Frame==null && b.Masks.Length==2,"clear never erases redactions");
            frame=Enumerable.Repeat((byte)255,320*180*4).ToArray();
            settings.Blackout(frame);
            int black=0;
            for(int y=0;y<180;y++)
            for(int x=0;x<320;x++)
            {
                int p=4*(y*320+x);
                bool covered=y>=110 && y<160 && ((x>=60 && x<120) || (x>=174 && x<234));
                int expected=covered?0:255;
                if(frame[p]!=expected || frame[p+1]!=expected || frame[p+2]!=expected)
                    throw new InvalidOperationException("incorrect mask edge at "+x+","+y);
                if(covered) black++;
            }
            Check(black==6000,"all redacted pixels including edges");
            bool rejected=false;
            try { settings.CheckExtent(new Size(180,320)); } catch(ArgumentException) { rejected=true; }
            Check(rejected,"reject a recording extent that no longer matches the redactions");
            page.Frame=new Rect(210,100,200,180);
            rejected=false;
            try { new Recording(page); } catch(ArgumentException) { rejected=true; }
            Check(rejected,"warn on clipped opening marks");
            strip.Close();
        }

        static void TestSpotlight()
        {
            var bounds=new Rect(0,0,240,150);
            var strip=new CaptureStrip(bounds,new Recording { Path="test.mp4" });
            var b=strip.tools.Ink.Canvas;
            strip.tools.ShowPalette(true);
            Check(strip.tools.KeyPressed(Key.J,ModifierKeys.None) && b.Tool==Tool.Spotlight,"spotlight selectable during a recording");
            b.SetStyle(Colors.Red,2);
            Draw(b,new Point(20,30),new Point(116,87));
            Draw(b,new Point(61,46),new Point(127,122));
            Draw(b,new Point(157,37),new Point(221,126));
            var shade=b.Current.Shade();
            var map=new byte[240*150];
            foreach(var box in shade)
                for(int y=(int)box.Top;y<box.Bottom;y++)
                for(int x=(int)box.Left;x<box.Right;x++) map[y*240+x]++;
            for(int y=0;y<150;y++)
            for(int x=0;x<240;x++)
            {
                bool focus=b.Current.Items.Any(m=>m.Bounds.Contains(new Point(x+.5,y+.5)));
                if(map[y*240+x]!=(focus?0:1)) throw new InvalidOperationException("overlap in spotlight shading");
            }
            Check(b.Current.Items.Count==3 && b.Current.Items[2].Scalable,"multiple editable spotlights");
            var source=Single(Color.FromRgb(147,216,255),240,150);
            var still=Photos.Flatten(source,b.Current);
            var raw=ReadPixels(source);
            strip.tools.Ink.Frame.Blend(raw);
            var expected=ReadPixels(still);
            int mismatch=0;
            for(int i=0;i<raw.Length;i++)
                if(i%4!=3 && Math.Abs(raw[i]-expected[i])>2) mismatch++;
            Check(mismatch==0,"live and still spotlight compositing agree");
            Check(Photos.Pixel(still,68,58).R==147 && Photos.Pixel(still,151,18).R<75,"focus visible over a single shade");
            var shield=b.Current.Copy();
            shield.Items.Add(new Mark(Tool.Cover,new[]{new Point(21,29),new Point(58,55)},Colors.Red,4));
            Check(Photos.Pixel(Photos.Flatten(source,shield),23,30)==Color.FromRgb(23,26,37),"opaque redactions above spotlight");
            b.Use(Tool.Pointer);
            Draw(b,new Point(157,84),new Point(162,84));
            Check(b.Active==2 && b.Current.Items[2].Bounds.Left==162,"live spotlight can move");
            b.ClearMarks();
            Check(strip.tools.Ink.Frame==null && b.Current.Shade()==null,"clearing restores normal brightness");
            b.Rewind(false);
            Check(strip.tools.Ink.Frame!=null && b.Current.Items.Count==3,"undo restores all spotlights");
            strip.Close();
        }

        static void TestLargeInk()
        {
            const int w=1200,h=840;
            var a=new Point(15,35);
            var b=new Point(1185,831);
            var marks=new[]{
                new Mark(Tool.Arrow,new[]{a,b},Colors.White,7),
                new Mark(Tool.Arrow,new[]{b,a},Colors.White,24),
                new Mark(Tool.Arrow,new[]{new Point(1144,5),new Point(-1,807)},Colors.White,1),
                new Mark(Tool.Line,new[]{new Point(2,842),new Point(1170,-6)},Colors.White,3),
                new Mark(Tool.Pen,new[]{a,new Point(720,35),new Point(1144,681),new Point(120,807),new Point(120,180),b},Colors.White,11),
                new Mark(Tool.Box,new[]{b,a},Colors.White,21),
                new Mark(Tool.Spotlight,new[]{new Point(-2,5),new Point(1199,811)},Colors.White,2)
            };
            foreach(var mark in marks)
            {
                var page=new Page(new Rect(0,0,w,h));
                page.Items.Add(mark);
                var reference=ReadPixels(Photos.Render(w,h,mark.Draw));
                var actual=new byte[reference.Length];
                InkFrame.From(page).Blend(actual);
                int changed=0;
                for(int i=0;i<actual.Length;i+=4)
                    if(actual[i]!=reference[i]) changed++;
                Check(changed==0,"large "+mark.Tool+" "+mark.Weight+" px differs from full rendering at "+changed+" pixels");
            }
        }

        static void TestInk()
        {
            TestLargeInk();
            TestPreparedInk();
            TestSpotlight();
            var board=new Board(new Size(360,204));
            var view=new Rect(0,0,240,136);
            board.Measure(view.Size); board.Arrange(view); board.UpdateLayout();
            Check(InkFrame.From(board.Current)==null,"no changes for a clean frame");
            board.SetStyle(Colors.Red,7);
            board.PointerDown(board.View(new Point(14,70)),MouseButton.Left,1,false);
            board.PointerMove(board.View(new Point(186,70)));
            var pixels=new byte[360*204*4];
            InkFrame.From(board.Current).Blend(pixels);
            Check(pixels[(70*360+155)*4+2]==255 && pixels[0]==0,"in-progress pen enters a live frame at physical scale");
            board.PointerUp(board.View(new Point(200,80)));
            board.Use(Tool.Highlighter);
            board.SetStyle(Colors.Lime,7);
            Draw(board,new Point(270,125),new Point(360,204));
            var after=new byte[pixels.Length];
            InkFrame.From(board.Current).Blend(after);
            int green=after[(188*360+303)*4+1];
            Check(green>90 && green<103 && after[(70*360+155)*4+2]==255,"translucent highlighting with opaque strokes");
            board.ClearMarks(); Check(InkFrame.From(board.Current)==null,"clear live annotations");
            board.Rewind(false); Check(board.Current.Items.Count==2,"undo clear");
            board.Rewind(true); Check(board.Current.Items.Count==0,"redo clear");
            board.Use(Tool.Step); Draw(board,new Point(10,10),new Point(10,10));
            board.Use(Tool.Arrow); Draw(board,new Point(350,202),new Point(2,2));
            InkFrame.From(board.Current).Blend(after);
            Check(board.Current.Items.Count==2 && board.Current.Frame==new Rect(0,0,360,204),"edge-clipped marks cannot change recording bounds");
            var cache=InkFrame.From(board.Current);
            board.Use(Tool.Box);
            Draw(board,new Point(118,10),new Point(212,184));
            board.Use(Tool.Highlighter);
            Draw(board,new Point(22,27),new Point(310,160));
            var raw=new byte[pixels.Length];
            var cold=new byte[pixels.Length];
            InkFrame.From(board.Current,cache).Blend(raw);
            InkFrame.From(board.Current).Blend(cold);
            Check(raw.SequenceEqual(cold),"reused marks match a clean render");
            var flat=Photos.Flatten(Single(Colors.Black,360,204),board.Current);
            var reference=new byte[pixels.Length];
            flat.CopyPixels(reference,360*4,0);
            int mismatches=0;
            for(int i=0;i<raw.Length;i++) if(i%4!=3 && Math.Abs(raw[i]-reference[i])>3) mismatches++;
            Check(mismatches<20,"recording matches still-image geometry, deviating channels "+mismatches);
        }
    }
}
