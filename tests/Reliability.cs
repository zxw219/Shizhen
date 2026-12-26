using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shizhen
{
    static partial class Smoke
    {
        static void TestTextBounds()
        {
            var tools=new RecordTools(new Rect(0,0,320,180),new Recording(),delegate{});
            var canvas=tools.Ink.Canvas;
            tools.ShowPalette(true);
            foreach(int length in new[]{12,40,48,60,96})
            {
                canvas.ClearMarks();
                canvas.Use(Tool.Text);
                string draft=new string('字',length);
                tools.Note.Text=draft;
                canvas.TypeHere(new Point(319,179),"");
                if(canvas.Current.Items.Count==0)
                {
                    Check(tools.Writing && tools.Note.Text==draft && tools.FitText.Visibility==Visibility.Visible,
                        "large label keeps its draft");
                    tools.FitText.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                var label=canvas.Current.Items.Single();
                Check(canvas.Current.Frame.Contains(label.Bounds) && label.Text==draft && tools.Note.Text=="" &&
                    tools.Ink.Frame!=null,"entire annotation in recording at "+length);
            }
            var tiny=new RecordTools(new Rect(0,0,64,96),new Recording(),delegate{});
            tiny.ShowPalette(true);
            var b=tiny.Ink.Canvas;
            b.Use(Tool.Text);
            tiny.Note.Text="校对";
            b.TypeHere(new Point(6,5),"");
            b.Active=0;
            var original=b.Current.Items[0];
            b.TypeHere(original.Points[0],original.Text);
            var longText=new string('图',96);
            tiny.Note.Text=longText; tiny.UpdateText();
            tiny.FitText.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(b.Current.Items[0]==original && tiny.Note.Text==longText && tiny.Revising,
                "oversized edits keep both the original and the input, even if fitting fails");
            tiny.Note.Text="修改"; tiny.UpdateText();
            Check(b.Current.Items[0].Text=="修改" && !tiny.Revising,"retry label after a size error");
            b.Active=0;
            b.SetStyle(Colors.Red,24);
            Check(b.Current.Frame.Contains(b.Current.Items[0].Bounds),"resize cannot push characters out of a recording");
            var still=new Board(Strip(0),false);
            Check(!still.EnterText(new Point(0,0),"多行\n"+longText,108) && !still.CanUndo,
                "failed still label does not create a partial entry");
            Check(still.EnterText(new Point(100,100),"第一行\nSecond line",128,true) &&
                still.Current.Frame.Contains(still.Current.Items[0].Bounds),"multiline fitted within bounds");
        }

        static void TestUnsavedImages()
        {
            var image=Strip(0);
            var scroll=new LongShot(image);
            Check(scroll.Append(Strip(77))==Joined.Added,"unsaved scroll fixture");
            var montage=Photos.Stitch(new[]{image,image},true,8);
            foreach(var result in new[]{scroll.Result(),montage})
            {
                var editor=new Editor(result,Rect.Empty,generated:true);
                Check(editor.Changed,"generated images protected before any new edits");
                editor.TogglePreview();
                Check(editor.Changed && editor.Preview.Output()==result,"preview does not consume unsaved result");
            }
            var file=new Editor(image,Rect.Empty);
            var board=(Board)((Grid)file.Content).Children[0];
            Check(!file.Changed,"untouched file");
            board.Frame(new Rect(0,0,100,150));
            Check(file.Changed,"crop without marks");
            board.Rewind(false); Check(!file.Changed,"undo to original frame");
            board.Rewind(true); Check(file.Changed,"redo crop");
            var capture=new Editor(image,Photos.Bounds(image));
            board=(Board)((Grid)capture.Content).Children[0];
            board.Frame(new Rect(2,4,130,142));
            Check(!capture.Changed,"ordinary capture can cancel without prompting");
            board.EnterText(new Point(12,12),"test");
            Check(capture.Changed,"new annotation is protected");
        }

        static void TestSealedMosaics()
        {
            // The entire output, not just the solid rectangle, must be independent of covered pixels.
            var shield=new Rect(65,40,30,40);
            var white=Single(Colors.White,160,120);
            var black=Photos.Render(160,120,dc=>{
                dc.DrawRectangle(Brushes.White,null,Photos.Bounds(white));
                dc.DrawRectangle(Brushes.Black,null,shield);
            });
            var cover=new Mark(Tool.Cover,new[]{shield.TopLeft,shield.BottomRight},Colors.Black,4);
            foreach(int weight in new[]{1,2,4,7,8,10,12,24})
            foreach(bool crop in new[]{false,true})
            {
                var page=new Page(crop?new Rect(69,24,67,85):Photos.Bounds(white));
                var mosaic=new Mark(Tool.Mosaic,new[]{new Point(50,30),new Point(110,90)},Colors.Red,weight);
                page.Items.Add(mosaic);
                var unsafeImage=ReadPixels(Photos.Flatten(black,page));
                page.Items.Insert(crop?0:1,cover);
                var actual=Photos.Flatten(black,page);
                var expected=Photos.Flatten(white,page);
                Check(ReadPixels(actual).SequenceEqual(ReadPixels(expected)),"solid cover before sampling at "+weight+" / "+crop);
                page.Items.Remove(cover);
                Check(unsafeImage.SequenceEqual(ReadPixels(Photos.Flatten(black,page))),"remove cover invalidates patch");
                if(weight!=4) continue;
                var file=Path.Combine(Out,"covered-"+crop+".png");
                Photos.Save(actual,file);
                Check(ReadPixels(Photos.Open(file)).SequenceEqual(ReadPixels(expected)),"protected PNG round trip");
                Check(ReadPixels(Local.PastedImage(Local.ImageData(actual))).SequenceEqual(ReadPixels(expected)),
                    "protected clipboard payload");
                var edit=new Editor(black,Rect.Empty);
                var board=(Board)((Grid)edit.Content).Children[0];
                board.Frame(page.Frame);
                board.Current.Items.AddRange(new[]{mosaic,cover});
                edit.TogglePreview();
                Check(ReadPixels(edit.Preview.Output()).SequenceEqual(ReadPixels(expected)),"protected preview");
                edit.TogglePreview();
                board.Active=1;
                board.Nudge(new Vector(20,0));
                Check(!ReadPixels(Photos.Flatten(black,board.Current)).SequenceEqual(ReadPixels(expected)),"move mask");
                board.Rewind(false);
                Check(ReadPixels(Photos.Flatten(black,board.Current)).SequenceEqual(ReadPixels(expected)),"undo mask edit");
            }
        }
    }
}
