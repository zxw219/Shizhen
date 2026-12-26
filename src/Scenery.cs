using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shizhen
{
    internal static class Scenery
    {
        public static BitmapSource Logo(int size)
        {
            return Photos.Render(size,size,dc => {
                dc.PushTransform(new ScaleTransform(size/48.0,size/48.0));
                dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(130,106,255), Color.FromRgb(66,43,214),60),null,new Rect(0,0,48,48),13,13);
                var stroke = new Pen(Brushes.White,3.5) {StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round, LineJoin=PenLineJoin.Round};
                dc.DrawGeometry(null,stroke,Geometry.Parse("M22,12 H14 Q11,12 11,15 V22 M26,36 H34 Q37,36 37,33 V26 M11,28 L17,34 M37,20 L31,14"));
                dc.DrawGeometry(Ui.Paint("#FFDE7D"),null,Geometry.Parse("M24,15 Q25,23 33,24 Q25,25 24,33 Q23,25 15,24 Q23,23 24,15Z"));
                dc.Pop();
            });
        }

        static LinearGradientBrush Fade(string top,string bottom)
        {
            return new LinearGradientBrush(Ui.Paint(top).Color,Ui.Paint(bottom).Color,90);
        }

        public static BitmapSource Landscape(bool dusk, int width=1200)
        {
            return Photos.Render(width,width*3/5,dc => {
                dc.PushTransform(new ScaleTransform(width/1200.0,width/1200.0));
                var sky=dusk?Fade("#171548","#F69F91"):Fade("#7F98F2","#FFC493");
                sky.GradientStops.Add(new GradientStop(Ui.Paint(dusk?"#8153AC":"#F9AFB7").Color,.64));
                dc.DrawRectangle(sky,null,new Rect(0,0,1200,460));
                var random=new Random(728);
                if(dusk)
                {
                    for(int i=0;i<155;i++)
                    {
                        double r=.35+1.15*random.NextDouble();
                        dc.DrawEllipse(Ui.White,null,new Point(random.Next(0,1200),random.Next(0,335)),r,r);
                    }
                }
                var sun=dusk?new Point(822,354):new Point(822,220);
                var glow=new RadialGradientBrush(Ui.Paint(dusk?"#FFE8AE":"#FFEB97").Color,Ui.Paint("#00FFB299").Color);
                dc.DrawEllipse(glow,null,sun,440,380);
                dc.DrawEllipse(Fade("#FFFBDF","#FFE68C"),null,sun,83,83);
                var cloud=Ui.Paint(dusk?"#49FBD0DB":"#76FFF6E3");
                dc.DrawGeometry(cloud,null,Geometry.Parse(
                    "M0,120 L84,129 158,132 195,143 314,157 182,151 125,147 132,153 0,139 Z "+
                    "M1200,168 L1070,180 1012,192 902,202 1117,194 1081,201 1200,193 Z "+
                    "M1200,239 L919,250 810,268 968,261 940,267 1200,251 Z "+
                    "M247,96 L315,99 404,113 349,111 Z M450,235 L561,238 666,254 531,248 Z"));
                var birdPen=new Pen(Ui.Paint("#3A3562"),3.4){ StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round };
                dc.DrawGeometry(null,birdPen,Geometry.Parse("M527,174 Q543,168 552,179 Q557,164 575,164 M607,132 Q617,130 623,138 Q628,128 638,127"));
                dc.DrawGeometry(dusk?Fade("#AF6C99","#F79E86"):Fade("#DF8DA8","#FFD190"),null,Geometry.Parse(
                    "M0,322 L190,306 215,299 281,311 369,306 490,261 513,270 548,268 580,295 716,333 797,348 937,292 969,301 1051,273 1200,286 V466 H0Z"));
                dc.DrawGeometry(dusk?Fade("#694581","#AD6B96"):Fade("#8668B9","#E698AF"),null,Geometry.Parse(
                    "M0,299 L153,218 245,255 273,249 376,184 441,246 465,245 560,316 623,323 692,360 781,377 818,367 882,358 948,324 1070,274 1185,199 1200,205 V468 H0Z"));
                dc.DrawGeometry(Ui.Paint(dusk?"#E692AD":"#FFE4D0"),null,Geometry.Parse(
                    "M262,256 L376,184 441,246 465,245 503,274 462,257 448,266 402,242 417,268 375,224 367,237 361,225 328,258 332,237 292,252 321,226 Z "+
                    "M1055,283 L1185,199 1200,205 1200,242 1182,225 1151,253 1150,238 1112,265 1128,246 Z"));
                dc.DrawGeometry(dusk?Fade("#443E83","#925FA0"):Fade("#6165BB","#B182C1"),null,Geometry.Parse(
                    "M0,255 L102,300 207,339 270,337 312,318 362,327 408,315 460,365 542,380 651,418 759,421 862,381 913,377 992,311 1042,317 1200,246 V474 H0Z"));
                var lake=dusk?Fade("#F1A290","#414B92"):Fade("#FFDCB6","#767DD5");
                lake.GradientStops.Add(new GradientStop(Ui.Paint(dusk?"#B480AC":"#F29CAD").Color,.34));
                dc.DrawRectangle(lake,null,new Rect(0,439,1200,290));
                var ripples=Ui.Paint(dusk?"#ADFFD39C":"#DCFFF3BE");
                for(int i=0;i<110;i++)
                {
                    double y=random.Next(442,660), x=795-(y-442)*.68+(random.NextDouble()-.5)*(y-300);
                    double w=random.Next(5,65);
                    dc.DrawRoundedRectangle(ripples,null,new Rect(x,y,w,1.1+1.8*random.NextDouble()),1,1);
                }
                dc.DrawGeometry(dusk?Fade("#2A2869","#503C86"):Fade("#434CA2","#8065AA"),null,Geometry.Parse(
                    "M0,280 L91,314 151,365 206,376 251,389 291,390 366,417 452,419 536,446 684,455 531,461 471,467 0,468 Z "+
                    "M1200,351 L1133,375 1021,396 982,422 906,434 827,444 975,452 934,459 1200,480 Z"));
                dc.DrawGeometry(Ui.Paint(dusk?"#222458":"#3D407E"),null,Geometry.Parse(
                    "M0,375 L96,395 244,463 310,467 460,511 537,520 470,524 392,523 465,538 209,553 0,544 Z "+
                    "M1200,379 L1102,398 1061,437 986,469 892,486 922,489 828,502 1088,516 1007,535 1200,554 Z"));
                var pine=Ui.Paint(dusk?"#0D1539":"#171F50");
                dc.DrawGeometry(pine,null,Geometry.Parse(
                    "M0,477 Q180,590 442,652 L660,694 733,685 687,678 749,662 835,647 882,625 978,601 1200,482 V728 H0Z"));
                var tree=Geometry.Parse("M0,-100 L-5,-77 -9,-70 -3,-72 -10,-57 -7,-58 -15,-47 -6,-51 -14,-36 -10,-39 -19,-27 -9,-30 -22,-8 -15,-12 -25,0 -2,-5 -2,11 2,11 2,-5 23,0 14,-11 20,-8 10,-29 19,-26 8,-46 14,-43 7,-58 11,-55 3,-72 8,-69Z");
                random=new Random(321);
                for(int x=-8;x<1220;x+=random.Next(5,14))
                {
                    if (x>515 && x<780) continue;
                    int side=x<600 ? x : 1200-x;
                    double y=511+Math.Max(0,side)*.4;
                    double h=(.22+.78*random.NextDouble())*(239-.41*side);
                    dc.PushTransform(new TranslateTransform(x,y));
                    dc.PushTransform(new ScaleTransform(h*.009,h*.01));
                    dc.DrawGeometry(pine,null,tree);
                    dc.Pop(); dc.Pop();
                }
                dc.Pop();
            });
        }
    }
}
