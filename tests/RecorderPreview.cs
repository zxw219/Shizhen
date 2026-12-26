using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shizhen
{
    static partial class Smoke
    {
        // The same drawing operations illustrate the screen overlay and its encoded output.
        static Page Demonstration(int frame)
        {
            var page=new Page(new Rect(0,0,1200,720));
            var red=Ui.Paint("#F14645").Color;
            if(frame<14 || frame>=135) return page;
            int n=Math.Min(100,2+(int)((frame-14)*2.5));
            var pen=new Point[n];
            for(int i=0;i<n;i++)
            {
                double a=-1.14+i*.068;
                pen[i]=new Point(822+115*Math.Cos(a)+3*Math.Sin(3*a),
                    218+105*Math.Sin(a)+6*Math.Cos(2*a)+i*.1);
            }
            page.Items.Add(new Mark(Tool.Pen,pen,red,7));
            if(frame>=61)
            {
                double u=Math.Min(1,(frame-60)/22.0);
                page.Items.Add(new Mark(Tool.Arrow,new[]{new Point(512,438),new Point(512+198*u,438-143*u)},Colors.White,7));
            }
            if(frame>=90 && frame<125)
            {
                page.Items.Add(new Mark(Tool.Step,new[]{new Point(472,463)},red,11,"1"));
                page.Items.Add(new Mark(Tool.Text,new[]{new Point(505,449)},Ui.Paint("#1B2150").Color,6,"落日余晖",480));
            }
            if(frame>=100 && frame<125)
            {
                double t=Math.Min(1,(frame-99)/10.0);
                page.Items.Add(new Mark(Tool.Spotlight,new[]{new Point(Math.Round(t*664),Math.Round(t*67)),
                    new Point(1200-Math.Round(t*219),720-Math.Round(t*344))},Colors.White,3));
                page.Items.Add(new Mark(Tool.Spotlight,new[]{new Point(435,429),new Point(633,499)},Colors.White,2));
            }
            return page;
        }

        static void PreviewRecorder()
        {
            Photos.Save(Photos.Flatten(Scenery.Landscape(false),Demonstration(118)),Path.Combine(Out,"spotlight.png"));
            var setup=new RecordDialog(new Rect(0,0,1920,1080),speakers,inputs,features);
            setup.SetDestination(@"D:\视频\拾帧录制 2026-12-24 153000.mp4");
            Preview(new Border {Background=Ui.White,Child=Detach(setup)},"record-setup",524,486);
            var masked=new RecordDialog(new Rect(0,0,320,180),speakers,inputs,features,new Recording(PreparedInk()));
            masked.mic.IsChecked=true;
            masked.SetDestination(@"D:\视频\拾帧录制 2026-12-26 153000.mp4");
            Preview(new Border {Background=Ui.White,Child=Detach(masked)},"record-protected",524,542);
            masked.Close();
            var nvenc=new EncoderInfo("fixture"," V....D gif\n V..... libx264\n V....D h264_nvenc\n A....D aac","Muxer mp4");
            var big=new RecordDialog(new Rect(0,0,3840,2160),speakers,inputs,nvenc);
            big.rate.SelectedItem=60;
            big.SetDestination(@"D:\视频\拾帧录制 2026-12-26 153000.mp4");
            Preview(new Border {Background=Ui.White,Child=Detach(big)},"record-fast",524,492);
            big.Close();
            var strip=new CaptureStrip(new Rect(0,0,1200,720),new Recording { Path="preview.mp4",Sources=Sound.System|Sound.Microphone, Rate=30 });
            strip.tools.Toggle.IsEnabled=strip.tools.MixButton.IsEnabled=true;
            strip.UpdateStatus();
            strip.tools.ShowPalette(true);
            using(var meter=new SoundMix(data=>{}))
            {
                meter.Put(Sound.System,new short[]{11000,8000},1,0);
                meter.Put(Sound.Microphone,new short[]{20000,10000},1,0);
                meter.Flush(1,true);
                strip.tools.Levels(meter,false);
            }
            var surface=new Grid();
            var board=strip.tools.Ink.Canvas;
            foreach(var item in Demonstration(99).Items)
            {
                board.Use(item.Tool);
                board.SetStyle(item.Color,item.Weight);
                if(item.Tool==Tool.Text) strip.tools.Note.Text=item.Text;
                board.PointerDown(item.Points[0],System.Windows.Input.MouseButton.Left,1,false);
                foreach(var point in item.Points) board.PointerMove(point);
                board.PointerUp(item.Points[item.Points.Length-1]);
            }
            board.Use(Tool.Pen);
            board.SetStyle(Ui.Paint("#F14645").Color,7);
            Check(board.CanUndo && board.Current.Items.Count==4,"demo drawn with live tools");
            surface.Children.Add(new Image {Source=Photos.Flatten(Scenery.Landscape(false),board.Current)});
            var bar=Ui.Box(Ui.Dark,0,Detach(strip));
            bar.Width=strip.Width; bar.Height=101; bar.VerticalAlignment=VerticalAlignment.Bottom;
            bar.Margin=new Thickness(0,0,0,26);
            surface.Children.Add(bar);
            surface.Children.Add(new Border {BorderBrush=Ui.Paint("#FA465E"),BorderThickness=new Thickness(2)});
            Preview(surface,"recording",1200,720);
            Check(strip.tools.Palette.ActualWidth<=strip.Width && strip.tools.Palette.ActualHeight>=36,"live palette fits controller");
            strip.tools.ShowMixer(true);
            bar.Height=strip.Height;
            Preview(surface,"record-mixer",1200,720);
            Check(strip.tools.Mixer.ActualWidth<=strip.Width && strip.tools.Mixer.ActualHeight>=36,"both mixer inputs fit");
            strip.tools.ShowMixer(false);
            board.Use(Tool.Text); strip.tools.Note.Text="给这一步加一句说明";
            bar.Height=strip.Height;
            Preview(surface,"record-text",1200,720);
            Check(strip.tools.Writing && strip.tools.Note.ActualWidth>=300,"note stays inside the excluded toolbar");
            board.Use(Tool.Pointer);
            board.PointerDown(new Point(523,462),System.Windows.Input.MouseButton.Left,2,false);
            Check(strip.tools.Revising,"manual text revision preview");
            bar.Height=strip.Height;
            Preview(surface,"record-edit",1200,720);
            board.Use(Tool.Pen); strip.tools.ShowMixer(true);
            foreach(int width in new[]{860,818,800,740,640,580,540,480,420,380,360})
            {
                board.Use(Tool.Text);
                strip.FitStrip(width);
                bar.Width=width;
                bar.Height=strip.Height;
                if(width==580 || width==360)
                    Preview(surface,width==580?"record-compact":"record-narrow",920,550);
                else
                {
                    surface.Measure(new Size(920,550));
                    surface.Arrange(new Rect(0,0,920,550));
                    surface.UpdateLayout();
                }
                CheckStrip(bar,width);
            }
            strip.Close(); setup.Close();
            var home=new Home(true);
            home.SavedMovie(@"D:\视频\拾帧录制.mp4");
            Preview((FrameworkElement)home.Content,"saved-movie",760,555);
            home.Close();
            var playback=new Playback(@"D:\视频\拾帧录制.mp4",24);
            playback.Ready(6.5,true);
            playback.Stage.Children.Add(new Image {Source=Photos.Flatten(Scenery.Landscape(false),Demonstration(99))});
            playback.Seek.Value=1.25; playback.Mark(true);
            playback.Seek.Value=.5; playback.Mark(false);
            Check(playback.Start==1.25 && playback.End==6.5,"invalid end keeps the last valid cut");
            playback.Seek.Value=5.75; playback.Mark(false);
            playback.Seek.Value=4.12;
            Check(playback.Start==1.25 && playback.End==5.75,"seeking does not move cut points");
            var preview=Detach(playback);
            Preview(preview,"record-review",884,640);
            Preview(preview,"record-review-small",644,422);
            playback.MoveHandle(true,99);
            Check(Math.Abs(playback.End-playback.Start-.1)<.0001,"trim handles cannot cross each other");
            playback.MoveHandle(true,-300); playback.MoveHandle(false,300);
            Check(playback.Start==0 && playback.End==6.5,"trim handles stay inside the movie");
            playback.Close();
        }

        static void CheckStrip(FrameworkElement bar,int width)
        {
            var seen=new System.Collections.Generic.List<Rect>();
            Action<DependencyObject> inspect=null;
            inspect=node=>{
                var view=node as FrameworkElement;
                if(view!=null && view.Visibility!=Visibility.Visible) return;
                if(node is Button || node is CheckBox || node is Slider || node is TextBox)
                {
                    var box=view.TransformToAncestor(bar).TransformBounds(new Rect(view.RenderSize));
                    string name=System.Windows.Automation.AutomationProperties.GetName(view)+" at "+width+" "+box;
                    Check(box.Width>=27.99 && box.Height>=27.99,"usable recording target "+name);
                    Check(box.Left>=-.01 && box.Top>=-.01 && box.Right<=width+.01 && box.Bottom<=bar.Height+.01,
                        "inside recording bar "+name);
                    box.Inflate(-.1,-.1);
                    Check(!seen.Exists(other=>other.IntersectsWith(box)),"separate controls "+name);
                    seen.Add(box);
                    return;
                }
                for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++) inspect(VisualTreeHelper.GetChild(node,i));
            };
            inspect(bar);
            Check(seen.Count>=35,"all recording controls present "+width+" count "+seen.Count);
        }

        static void RecorderDemo()
        {
            const int count=156,w=1200,h=720;
            string path=Path.Combine(Out,"recorder-demo.mp4");
            if(File.Exists(path)) File.Delete(path);
            var original=Scenery.Landscape(false);
            byte[] clean=new byte[w*h*4],frame=new byte[w*h*4];
            original.CopyPixels(clean,w*4,0);
            using(var movie=new Movie(path,w,h,24,true))
            using(var sound=new SoundMix(movie.WriteSound))
            {
                for(int tick=0;tick<count;tick++)
                {
                    sound.Flush(tick*2000);
                    if(tick==0 || tick>=14 && tick<=54 || tick>=61 && tick<=82 ||
                        tick==90 || tick>=100 && tick<=109 || tick==125 || tick==135)
                    {
                        Buffer.BlockCopy(clean,0,frame,0,clean.Length);
                        var ink=InkFrame.From(Demonstration(tick));
                        if(ink!=null) ink.Blend(frame);
                    }
                    movie.Write(frame);
                }
                sound.Flush(count*2000,true);
                movie.Finish();
            }
            CheckSilentTrack(path,count);
            var final=DecodeFixture(path,"-map 0:v:0 -vf crop=2:2:472:462 -pix_fmt bgr24 -f rawvideo");
            Check(final.Length==count*12,"all demonstration frames decoded");
            var light=DecodeFixture(path,"-map 0:v:0 -vf crop=2:2:100:90 -pix_fmt gray -f rawvideo");
            Check(light[90*4]>light[114*4]+32 && Math.Abs(light[138*4]-light[90*4])<8,"spotlight appears and clears in video");
        }
    }
}
