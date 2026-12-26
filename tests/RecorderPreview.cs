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
            var setup=new RecordDialog(new Rect(0,0,1920,1080),true,true);
            setup.SetDestination(@"D:\视频\拾帧录制 2026-12-24 153000.mp4");
            Preview(new Border {Background=Ui.White,Child=Detach(setup)},"record-setup",524,440);
            var masked=new RecordDialog(new Rect(0,0,320,180),true,true,new Recording(PreparedInk()));
            masked.SetDestination(@"D:\视频\拾帧录制 2026-12-26 153000.mp4");
            Preview(new Border {Background=Ui.White,Child=Detach(masked)},"record-protected",524,492);
            masked.Close();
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
            bar.Width=580;
            Preview(surface,"record-compact",920,550);
            strip.Close(); setup.Close();
            var home=new Home(true);
            home.SavedMovie(@"D:\视频\拾帧录制.mp4");
            Preview((FrameworkElement)home.Content,"saved-movie",760,555);
            home.Close();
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
