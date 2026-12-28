using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shizhen
{
    static partial class Smoke
    {
        static void Draw(Board b,Point start,Point end)
        {
            b.PointerMove(b.View(start));
            b.PointerDown(b.View(start),MouseButton.Left,1,false);
            b.PointerMove(b.View(end));
            b.PointerUp(b.View(end));
        }

        static void TestEraser(BitmapSource photo)
        {
            var b=new Board(photo,false);
            var view=new Rect(0,0,840,560);
            b.Measure(view.Size); b.Arrange(view); b.UpdateLayout();
            b.Use(Tool.Pen);
            b.SetStyle(Colors.Red,11);
            Draw(b,new Point(80,95),new Point(80,95));
            var tap=b.Current.Items.Single();
            Check(tap.Points.Length==1 && tap.Bounds.Width==11 && tap.Hits(new Point(80,95),1),"pen tap produces an editable dot");
            var image=Photos.Flatten(photo,b.Current);
            Check(Photos.Pixel(image,80,95)==Colors.Red,"tap exported in a still image");
            b.PointerDown(b.View(new Point(140,30)),MouseButton.Left,1,false);
            for(int y=31;y<=150;y++) b.PointerMove(b.View(new Point(140,y)));
            b.PointerMove(b.View(new Point(140,145)));
            b.PointerUp(b.View(new Point(180,145)));
            Check(b.Current.Items.Last().Points.Length==4,"straight segments compact without losing turns");
            b.Use(Tool.Step);
            Draw(b,new Point(225,95),new Point(225,95));
            Draw(b,new Point(225,370),new Point(225,370));
            b.Use(Tool.Mosaic); Draw(b,new Point(305,65),new Point(355,125));
            b.Use(Tool.Cover); Draw(b,new Point(420,65),new Point(530,125));
            b.Use(Tool.Eraser);
            b.PointerDown(b.View(new Point(80,95)),MouseButton.Left,1,false);
            Check(b.Current.Items.Count==5,"erase on press");
            b.Cancel();
            Check(b.Current.Items.Count==6,"cancel an eraser gesture");
            b.Use(Tool.Eraser);
            Draw(b,new Point(45,95),new Point(650,95));
            Check(b.Current.Items.Count==3 && b.Current.Items[0].Text=="1" && b.Current.Covers().Count==2,
                "fast erase sweeps multiple marks, numbers update and masks stay intact");
            Check(Photos.Pixel(Photos.Flatten(photo,b.Current),475,95)==Color.FromRgb(23,26,37),"redaction survives eraser");
            b.Rewind(false);
            Check(b.Current.Items.Count==6 && b.Current.Items[3].Text=="2","multi-stroke erase is a single undo");
            b.Rewind(true);
            Check(b.Current.Items.Count==3,"redo erase");
            b.Use(Tool.Pen);
            b.ChangeWeight(100); Check(b.Weight==24,"maximum stroke size");
            b.ChangeWeight(-100); Check(b.Weight==1,"minimum stroke size");
            b.Use(Tool.Cover); b.ChangeWeight(5); Check(b.Weight==1,"cover ignores width");
            var live=new Board(new Size(320,240));
            live.Measure(new Size(320,240)); live.Arrange(new Rect(0,0,320,240));
            live.SetStyle(Colors.Yellow,11);
            Draw(live,new Point(88,102),new Point(88,102));
            var bgra=new byte[320*240*4]; InkFrame.From(live.Current).Blend(bgra);
            Check(bgra[(102*320+88)*4+2]==255,"live dot drawn");
            live.Use(Tool.Eraser); Draw(live,new Point(88,102),new Point(88,102));
            Check(InkFrame.From(live.Current)==null,"real-time erase has no stale pixels");
            live.Rewind(false); Check(live.Current.Items.Count==1,"live erase undo");
        }

        static void TestCards()
        {
            var home=new Home(true);
            var body=(Grid)((Border)home.Content).Child;
            var host=(Border)body.Children[4];
            var first=new CaptureRecord(Single(Colors.Black,45,17));
            var second=new CaptureRecord(Single(Colors.White,45,17));
            home.Remember(first);
            var cards=((WrapPanel)((ScrollViewer)host.Child).Content).Children;
            var original=cards[0];
            home.Remember(second);
            Check(cards.Count==2 && cards[1]==original,"unchanged cards survive a new capture");
            var menu=new ContextMenu();
            home.FillHistoryMenu(menu,first);
            Check(menu.Items.OfType<MenuItem>().Any(m=>m.Header.ToString().Contains("最新一张")),"compare with newest");
            home.Remember(first);
            home.FillHistoryMenu(menu,first);
            Check(cards[0]==original && cards.Count==2 &&
                menu.Items.OfType<MenuItem>().Any(m=>m.Header.ToString().Contains("上一张")),"reorder updates comparison target");
            var keep=cards[1];
            var cell=(Grid)((Border)original).Child;
            var remove=cell.Children.OfType<Button>().Single(b=>b.ToolTip.ToString().Contains("从本次截图移除"));
            var bar=(StackPanel)((DockPanel)body.Children[3]).Children[0];
            var undo=bar.Children.OfType<Button>().Single(b=>b.ToolTip.ToString().Contains("撤销删除"));
            var batch=bar.Children.OfType<Button>().Single(b=>b.ToolTip.ToString().Contains("移除选中"));
            Check(remove.Visibility==Visibility.Visible && undo.Visibility==Visibility.Collapsed,"visible remove target on each card");
            remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(cards.Count==1 && cards[0]==keep && undo.Visibility==Visibility.Visible,"remove only the chosen image without rebuilding its neighbor");
            home.SelectAll();
            Check(home.picked.Count==1 && home.picked[0]==second.Picture && batch.IsEnabled,"select all works on the final card");
            home.RemoveRecent(null);
            Check(cards.Count==0 && host.Child is Border && undo.Visibility==Visibility.Visible,"undo still accessible on empty shelf");
            undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(cards.Count==1 && ((Border)cards[0]).Tag==second && undo.Visibility==Visibility.Visible,"restore last removal first");
            home.UndoRemoval();
            Check(cards.Count==2 && ((Border)cards[0]).Tag==first && ((Border)cards[1]).Tag==second &&
                undo.Visibility==Visibility.Collapsed,"restore exact records and order");
            home.ToggleSelection();
            Check(!batch.IsEnabled && batch.Visibility==Visibility.Visible,"empty multiselection cannot remove");
            home.SelectAll();
            Check(batch.IsEnabled,"can remove multiple images at once");
            batch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(cards.Count==0 && home.picked.Count==0,"delete selection exits batch mode");
            home.UndoRemoval();
            Check(cards.Count==2 && ((Border)cards[0]).Tag==first && ((Border)cards[1]).Tag==second,"undo entire batch in order");
            home.RemoveRecent(first.Picture);
            home.ExpireRemovals();
            home.UndoRemoval();
            Check(cards.Count==1 && ((Border)cards[0]).Tag==second && undo.Visibility==Visibility.Collapsed,"expiry releases undo");
            home.RemoveRecent(second.Picture);
            home.Remember(first);
            home.UndoRemoval();
            Check(cards.Count==1 && ((Border)cards[0]).Tag==first,"undo cannot overwrite newly pasted images");
            home.RemoveRecent(first.Picture);
            home.Forget();
            home.UndoRemoval();
            Check(cards.Count==0 && undo.Visibility==Visibility.Collapsed,"clear also purges undo");
            home.Remember(second);
            home.Remember(first);
            original=cards[0];
            home.SelectAll();
            for(int i=0;i<12;i++) home.Remember(Single(Colors.Red,25+i,19));
            home.FillHistoryMenu(menu,first);
            Check(cards.Count==12 && !cards.Contains(original) && home.picked.Count==0 && menu.Items.Count==0,
                "eviction removes selection, menu and old card");
            home.Close();
        }

        static bool ToolbarTargets(Panel panel,Grid root,Rect room)
        {
            bool copy=false;
            foreach(UIElement item in panel.Children)
            {
                if(item.Visibility!=Visibility.Visible || !item.IsEnabled) continue;
                if(item is Panel) { copy|=ToolbarTargets((Panel)item,root,room); continue; }
                var button=item as Button;
                if(button==null) continue;
                var box=button.TransformToAncestor(root).TransformBounds(new Rect(button.RenderSize));
                var center=box.TopLeft+new Vector(box.Width/2,box.Height/2);
                // Raw visual hit testing includes hidden badges. Match WPF input filtering offscreen.
                DependencyObject node=null;
                VisualTreeHelper.HitTest(root,child=>{
                    var element=child as UIElement;
                    return element!=null && (element.Visibility!=Visibility.Visible || !element.IsHitTestVisible)
                        ?HitTestFilterBehavior.ContinueSkipSelfAndChildren:HitTestFilterBehavior.Continue;
                },hit=>{ node=hit.VisualHit; return HitTestResultBehavior.Stop; },new PointHitTestParameters(center));
                while(node!=null && node!=button) node=VisualTreeHelper.GetParent(node);
                Check(node==button && room.Contains(box),"visible and unobstructed target "+button.ToolTip+" at "+room.Width+" "+box);
                if(button.ToolTip.ToString().Contains("复制到剪贴板"))
                {
                    Check(box.Width>=90 && box.Height>=28,"usable copy button at "+room.Width+" "+box);
                    copy=true;
                }
            }
            return copy;
        }

        static void TestInput()
        {
            TestCards();
            var smallIcon=(Image)Ui.Icon("copy",Ui.White,18);
            var largeIcon=(Image)Ui.Icon("copy",Ui.White,30);
            Check(smallIcon!=largeIcon && smallIcon.Width==18 && largeIcon.Width==30 &&
                smallIcon.Source.IsFrozen && smallIcon.Source==largeIcon.Source &&
                smallIcon.Source!=((Image)Ui.Icon("copy",Ui.Ink)).Source,"share only identical immutable artwork");
            int releases=0;
            var photo=Scenery.Landscape(false);
            TestEraser(photo);
            var b=new Board(photo,true);
            var view=new Rect(0,0,800,480);
            b.Measure(view.Size); b.Arrange(view); b.UpdateLayout();
            Check(Math.Abs(b.Scale-2.0/3)<.000001,"desktop scale actually 150%");
            b.Selected=()=>releases++;
            b.Windows.Add(new Rect(120,72,850,580));
            var nested=new Board(photo,true);
            nested.Measure(view.Size); nested.Arrange(view);
            nested.Windows.Add(b.Windows[0]); nested.Windows.Add(b.Windows[0]);
            nested.Windows.Add(new Rect(36,24,1080,658));
            nested.CycleWindow(nested.View(new Point(275,210)),1);
            Draw(nested,new Point(277,212),new Point(277,212));
            Check(nested.Current.Frame==nested.Windows[2],"wheel picks next distinct window despite hand jitter");
            nested.Crop=true;
            nested.PointerDown(nested.View(new Point(120,102)),MouseButton.Left,1,false);
            nested.PointerUp(nested.View(new Point(400,152)),true);
            Check(nested.Current.Frame==new Rect(120,102,280,280),"shift selects square");
            var single=new Board(photo,true);
            single.Measure(view.Size); single.Arrange(view);
            single.Windows.Add(b.Windows[0]);
            var click=single.View(new Point(345,230));
            single.PointerDown(click,MouseButton.Left,1,false); single.PointerUp(click);
            Check(single.Current.Frame==b.Windows[0],"stationary click snaps without earlier mouse motion");
            Draw(b,new Point(330,191),new Point(330,191));
            Check(b.Current.Frame==b.Windows[0] && releases==1,"click window snap");
            b.Crop=true;
            Draw(b,new Point(1080,606),new Point(50,47));
            Check(b.Current.Frame==new Rect(50,47,1030,559),"reverse drag @ 150%");
            Draw(b,new Point(375,170),new Point(400,187));
            Check(b.Current.Frame==new Rect(75,64,1030,559),"move selection");
            b.Edge(Grip.North,true);
            Check(b.Current.Frame.Y==63,"expand north");
            b.Use(Tool.Arrow);
            Draw(b,new Point(617,370),new Point(762,263));
            b.Use(Tool.Box);
            Draw(b,new Point(244,153),new Point(404,268));
            Check(b.Current.Items.Count==2,"two markings");
            var published=Photos.Flatten(photo,b.Current);
            var session=new CaptureRecord(published,b);
            Check(session.Marks.Length==2 && session.Background.PixelWidth==1030 && session.Pixels==2*1030*560,"editable crop memory");
            Check(session.Marks[0].Points[0]==new Point(542,307),"history localized mark");
            var reopened=new Editor(session.Background,Rect.Empty,Job.Edit,session.Marks);
            var again=(Board)((Grid)reopened.Content).Children[0];
            again.Measure(view.Size); again.Arrange(view); again.UpdateLayout();
            Draw(again,new Point(542,307),new Point(533,300));
            Check(again.Active==0 && again.Current.Items[0].Points[0]==new Point(533,300),"move an earlier annotation");
            Check(session.Marks[0].Points[0]==new Point(542,307),"re-edit independent of original");
            b.Use(Tool.Pointer);
            Draw(b,new Point(617,370),new Point(607,340));
            Check(b.Active==0 && b.Current.Items[0].Points[1]==new Point(752,233),"direct select and move");
            Draw(b,new Point(752,233),new Point(820,175));
            Check(b.Active==0 && b.Current.Items[0].Points[1]==new Point(820,175),"reshape arrow");
            Draw(b,new Point(244,153),new Point(244,153));
            Draw(b,new Point(404,268),new Point(430,283));
            Check(b.Active==1 && b.Current.Items[1].Bounds.BottomRight==new Point(430,283),"resize prior box");
            b.Nudge(new Vector(2500,-2500));
            Check(b.Current.Frame.Contains(b.Current.Items[1].Bounds),"nudge cannot lose a mark outside the frame");
            b.Rewind(false);
            Draw(b,new Point(607,340),new Point(607,340));
            b.SetStyle(Colors.Yellow,7);
            Check(b.Current.Items[0].Color==Colors.Yellow && b.Current.Items[0].Weight==7,"active style");
            b.Duplicate();
            Check(b.Active==2 && b.Current.Items.Count==3,"duplicate");
            b.Remove();
            Check(b.Current.Items.Count==2,"delete");
            b.Rewind(false);
            Check(b.Current.Items.Count==3,"restore");
            b.Use(Tool.Pen);
            b.PointerDown(b.View(new Point(452,255)),MouseButton.Left,1,false);
            b.PointerMove(b.View(new Point(600,280)));
            Check(b.Current.Items.Count==4,"pending gesture");
            b.Cancel();
            Check(b.Current.Items.Count==3 && !b.Busy,"escape cancels only draft");
            b.Use(Tool.Cover);
            Draw(b,new Point(402,184),new Point(313,157));
            var flattened=Photos.Flatten(photo,b.Current);
            var secure=new CaptureRecord(flattened,b);
            Check(secure.Background==flattened && secure.Marks.Length==0,"no layers underneath cover");
            b.Rewind(false);
            b.Use(Tool.Mosaic); Draw(b,new Point(402,184),new Point(313,157));
            var filtered=Photos.Flatten(photo,b.Current);
            var protectedRecord=new CaptureRecord(filtered,b);
            Check(protectedRecord.Background==filtered && protectedRecord.Marks.Length==0,"no layers under mosaic");
            b.Rewind(false); b.Use(Tool.Cover); Draw(b,new Point(402,184),new Point(313,157));
            Check(Photos.Pixel(flattened,246,100)==Color.FromRgb(23,26,37),"concealment in cropped view");
            b.Use(Tool.Text);
            b.EnterText(new Point(80,361),"日落 · 版本 02");
            Check(b.Current.Items.Last().Text=="日落 · 版本 02","text");
            b.Use(Tool.Step); Draw(b,new Point(115,139),new Point(115,139));
            Check(b.Current.Items.Last().Text=="1","first number");
            b.Use(Tool.Pointer); Draw(b,new Point(115,139),new Point(115,139));
            b.Duplicate();
            Check(b.Current.Items.Last().Text=="2","sequential duplicates");
            Draw(b,new Point(105,132),new Point(105,132)); b.Remove();
            Check(b.Current.Items.Last().Text=="1","renumber after delete");
            b.Rewind(false);
            Check(b.Current.Items.Last().Text=="2","undo renumber");
            b.Use(Tool.Oval); Draw(b,new Point(160,160),new Point(400,400));
            Check(b.Current.Items.Last().Tool==Tool.Oval,"ellipse");

            b.PointerDown(b.View(new Point(160,160)),MouseButton.Left,1,false);
            b.PointerUp(b.View(new Point(400,200)),true);
            var circle=b.Current.Items.Last().Bounds;
            Check(circle.Width==circle.Height && circle.Height==240,"shift circle");
            Check(Layout.Constrain(Tool.Arrow,new Point(500,300),new Point(260,310),b.Current.Frame)==new Point(260,300),"horizontal arrow");
            Check(Layout.Constrain(Tool.Arrow,new Point(500,300),new Point(260,140),b.Current.Frame)==new Point(300,100),"diagonal arrow");
            Check(Layout.Constrain(Tool.Box,new Point(500,300),new Point(1090,140),b.Current.Frame).Y==63,"square within selection");
            var labels=new Board(photo,false);
            labels.Measure(view.Size); labels.Arrange(view); labels.UpdateLayout();
            var inner=new Rect(200,100,370,225);
            labels.Frame(inner);
            labels.EnterText(new Point(565,318),"请核对这一段文字在靠近右下角时也能完整显示",202);
            var paragraph=labels.Current.Items[0];
            Check(inner.Contains(paragraph.Bounds) && paragraph.Bounds.Height>44,"wrap label and keep inside frame");
            labels.Use(Tool.Step);
            labels.SetStyle(Colors.White,4);
            Draw(labels,inner.BottomRight,inner.BottomRight);
            var step=labels.Current.Items.Last();
            Check(inner.Contains(step.Bounds),"step clamped to edge");
            var badge=Photos.Flatten(photo,labels.Current);
            int dark=0;
            var at=step.Points[0]-inner.TopLeft;
            for(int x=-6;x<=6;x++)
            for(int y=-8;y<=8;y++)
                if(Photos.Pixel(badge,(int)at.X+x,(int)at.Y+y).R<125) dark++;
            Check(dark>5,"visible counter on white step");
            var quick=new Board(photo,true);
            quick.Measure(view.Size); quick.Arrange(view); quick.UpdateLayout();
            quick.Selected=()=>releases++;
            Draw(quick,new Point(100,122),new Point(100,122));
            Check(!quick.Ready && releases==1,"empty click not copied");
            Draw(quick,new Point(0,0),new Point(1200,720));
            Check(quick.Ready && releases==2,"quick capture only once");

            var tall=new Board(Single(Colors.Red,120,24000),false);
            tall.Measure(view.Size); tall.Arrange(view); tall.UpdateLayout();
            double original=tall.Scale;
            var middle=tall.ImagePoint(new Point(400,240));
            tall.ActualPixels();
            Check(Math.Abs(tall.PixelScale-1)<.0001,"large scroll reaches 100% "+tall.PixelScale+" / "+original);
            Check((tall.ImagePoint(new Point(400,240))-middle).Length<2,"zoom anchored on same pixel");
            tall.ResetView();
            Check(tall.Scale==original,"reset fits whole image");

            var pin=new Pin(photo) {Left=100,Top=100};
            pin.ZoomAt(new Point(),.25);
            var atPin=new Point(83,49);
            double pinX=pin.Left+atPin.X,pinY=pin.Top+atPin.Y;
            pin.ScaleBy(1,atPin,false);
            Check(Math.Abs(pin.Left+atPin.X*1.12-pinX)<.001 && Math.Abs(pin.Top+atPin.Y*1.12-pinY)<.001,"pin retains cursor anchor");
            pin.ZoomAt(new Point(),.98); pin.ScaleBy(1,new Point(),false);
            Check(pin.Level==1,"pin zoom snaps to native size");
            pin.ScaleBy(1,new Point(),true); Check(Math.Abs(pin.Level-1.01)<.0001,"pin fine zoom");
            pin.SetOpacity(-1); Check(pin.Opacity==.15,"opacity floor");
            pin.SetOpacity(2); Check(pin.Opacity==1,"opacity ceiling");
            pin.SetOpacity(.75); Check(pin.Opacity==.75,"pin opacity readout");
            var options=Pin.Placements(new Size(560,48),new Size(30,24),new Point());
            Check(options[0].Point.Y==24 && options[1].Point.Y==-48 && options[0].Point.X==-265,"toolbar positions clear a tiny pin");
            pin.SetOpacity(1);
            pin.ZoomAt(new Point(),.60);
            var stage=new StackPanel {Background=Ui.Paper};
            var framed=Ui.Box(Ui.Dark,0,Detach(pin));
            framed.Width=pin.Width; framed.Height=pin.Height; framed.Margin=new Thickness(0,18,0,0);
            pin.Toolbar.HorizontalAlignment=HorizontalAlignment.Center;
            stage.Children.Add(framed); stage.Children.Add(pin.Toolbar);
            Preview(stage,"pin",760,520);
            Check(pin.Toolbar.DesiredSize.Width<=610 && pin.Toolbar.ActualHeight>=40,"pin toolbar natural size");
            var longPin=new Pin(Single(Colors.White,160,20000));
            longPin.ZoomAt(new Point(),1);
            longPin.Pan(new Vector(500,-40000));
            Check(longPin.Offset.X==0 && longPin.Offset.Y==longPin.Height-20000,"pan to last row of a long pinned image");
            longPin.Fit();
            Check(longPin.Level<1 && Math.Abs(longPin.Offset.Y)<1,"fit restores long image");
            longPin.ResizeAt(new Point(),1,new Size(1440,900),1.5);
            Check(Math.Abs(longPin.Width-160/1.5)<.001 && longPin.Height==600,"pin uses physical work area on the current display at 150%");
            longPin.ResizeAt(new Point(),null,new Size(1440,900),1.5);
            Check(Math.Abs(longPin.Height-444)<.001 && Math.Abs(longPin.Level-.0333)<.0001,"fit uses the current display height and keeps a viewport for the toolbar");
            longPin.ResizeAt(new Point(),null,new Size(1080,1920),2);
            Check(Math.Abs(longPin.Height-710.4)<.001 && longPin.Width>=24,"portrait 200% monitor refits long pin");
            longPin.Close();
            bool editRequested=false;
            pin.Edit=()=>editRequested=true;
            var edit=pin.ContextMenu.Items.OfType<MenuItem>().Single(item=>item.InputGestureText=="E");
            edit.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(editRequested,"pinned image reopens in the manual editor");
            pin.Close();

            var main = new Home(true);
            var reference=Photos.Flatten(photo,new Page(new Rect(168,112,560,478)));
            main.Remember(reference);
            main.Remember(Scenery.Landscape(true));
            var annotated=new Page(new Rect(66,40,1056,594));
            annotated.Items.Add(new Mark(Tool.Oval,new []{new Point(717,115),new Point(927,325)},Colors.White,6));
            annotated.Items.Add(new Mark(Tool.Arrow,new []{new Point(546,394),new Point(726,278)},Ui.Paint("#F14645").Color,10));
            var exampleBoard=new Board(photo,false);
            exampleBoard.Frame(annotated.Frame); exampleBoard.Current.Items.AddRange(annotated.Items);
            main.Remember(new CaptureRecord(Photos.Flatten(photo,annotated),exampleBoard));
            Preview((FrameworkElement)main.Content,"gallery",932,648);
            Preview((FrameworkElement)main.Content,"gallery-small",760,555);
            Preview((FrameworkElement)main.Content,"gallery-short",780,472);
            main.RemoveRecent(reference);
            Preview((FrameworkElement)main.Content,"gallery-undo",932,648);
            main.UndoRemoval();
            main.ToggleSelection();
            main.PickRecent(reference);
            Check(main.picked.Count==1 && !main.comparePicked.IsEnabled,"one item is not a comparison");
            main.Remember(photo);
            main.PickRecent(photo);
            Check(!main.comparePicked.IsEnabled,"incompatible sizes cannot compare");
            main.PickRecent(reference);
            var dusk=Scenery.Landscape(true);
            main.Remember(dusk); main.PickRecent(dusk);
            Check(main.picked.Count==2 && main.picked[0]==photo && main.picked[1]==dusk && main.comparePicked.IsEnabled,
                "history order follows selection and reindexes after a removal");
            Preview((FrameworkElement)main.Content,"gallery-select",932,648);
            Preview((FrameworkElement)main.Content,"gallery-select-small",760,472);
            var viewport=(Border)main.Content;
            var body=(Grid)viewport.Child;
            Preview(viewport,"gallery-mini",620,355);
            double ratio=body.LayoutTransform.Value.M11;
            Check(ratio>.74 && ratio<.76 && body.ActualWidth>=759 && body.ActualHeight>=471 &&
                body.ActualWidth*ratio<=621 && body.ActualHeight*ratio<=356,"small high-DPI work area preserves the complete main window");
            viewport.Measure(new Size(932,648)); viewport.Arrange(new Rect(0,0,932,648)); viewport.UpdateLayout();
            Check(body.LayoutTransform.Value.IsIdentity,"restoring the window restores normal control sizes");
            main.SelectAll();
            Check(main.picked.Count==5 && main.picked[0]==reference && !main.comparePicked.IsEnabled,"select all uses chronology");
            main.ToggleSelection();
            Check(main.picked.Count==0,"cancel multi selection releases references");
            var editor = new Editor(photo,new Rect(0,0,1200,720));
            var grid=(Grid)editor.Content;
            var surface=(Board)grid.Children[0];
            surface.Frame(new Rect(115,100,955,464));
            surface.Use(Tool.Box);
            Preview(grid,"overlay",1200,720);
            var dock=(Border)((Canvas)grid.Children[1]).Children[0];
            Check(dock.Visibility==Visibility.Visible && Canvas.GetLeft(dock)>=0 &&
                Canvas.GetLeft(dock)+dock.DesiredSize.Width<=1200 && Canvas.GetTop(dock)+dock.DesiredSize.Height<=720,
                "overlay toolbar in bounds");
            var rows=(StackPanel)dock.Child;
            Preview(grid,"overlay-medium",1000,600);
            Check(rows.Children.Count==2 && dock.DesiredSize.Width<=980,"single action row fits medium overlay");
            Preview(grid,"overlay-wide",930,558);
            Check(rows.Children.Count==2 && dock.DesiredSize.Width<=910 && dock.LayoutTransform.Value.M11>=.90,
                "minor scaling keeps a single row with comfortable hit targets");
            Preview(grid,"overlay-compact",690,414);
            Check(rows.Children.Count==3 && dock.DesiredSize.Width>=600 && dock.DesiredSize.Width<=670,
                "narrow overlay wraps actions without shrinking them to the previous layout width");
            Check(Canvas.GetLeft(dock)+dock.DesiredSize.Width<=690 && Canvas.GetTop(dock)+dock.DesiredSize.Height<=414,"compact bounds");
            Preview(grid,"overlay",1200,720);
            Check(rows.Children.Count==2,"action row reflows when the window grows");
            var normal=new Point(Canvas.GetLeft(dock),Canvas.GetTop(dock));
            editor.MoveToolbar(new Point(-500,-900));
            Check(Canvas.GetLeft(dock)==10 && Canvas.GetTop(dock)==10,"toolbar drag confined to top left");
            editor.MoveToolbar(new Point(128,44));
            surface.Use(Tool.Pen);
            Check(Canvas.GetLeft(dock)==128 && Canvas.GetTop(dock)==44,"changing tools retains the custom toolbar position");
            editor.MoveToolbar(new Point(5000,8000));
            Check(Canvas.GetLeft(dock)+dock.DesiredSize.Width<=1190 && Canvas.GetTop(dock)+dock.DesiredSize.Height<=710,"manual dock cannot lose the export controls");
            surface.Use(Tool.Box);
            editor.MoveToolbar(null);
            Check(new Point(Canvas.GetLeft(dock),Canvas.GetTop(dock))==normal,"reset returns to automatic docking");
            foreach(int width in new[]{320,360,420,540,690,768,930,1000,1200})
            {
                var room=new Rect(0,0,width,width*.65);
                grid.Measure(room.Size); grid.Arrange(room); grid.UpdateLayout();
                foreach(Tool tool in Enum.GetValues(typeof(Tool)))
                {
                    surface.Use(tool);
                    grid.UpdateLayout();
                    var toolbar=new Rect(new Point(Canvas.GetLeft(dock),Canvas.GetTop(dock)),dock.DesiredSize);
                    Check(room.Contains(toolbar) && toolbar.Width>=width*.65,"toolbar remains usable after reflow: "+width+" "+tool);
                    Check(ToolbarTargets(rows,grid,room),"copy accessible for "+tool+" at "+width);
                }
            }
            editor.Close();
        }
    }
}
