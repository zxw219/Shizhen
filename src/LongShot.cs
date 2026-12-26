using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shizhen
{
    internal enum Joined { Still, Added, Backward, Uncertain, Limit }

    // If more than one shift fits, keep the last verified frame.
    internal sealed class LongShot
    {
        // Keep the right (or bottom) scrollbar strip separate from the eight main bands.
        const int Bands=9;
        int breadth,length,stride;
        public bool Across { get; private set; }
        public bool CanSwitch { get { return Count==1 && breadth>=96; } }
        readonly List<byte[]> strips=new List<byte[]>();
        byte[] last,previous;
        ulong[] signatures,scratch;
        int keptStart,previousStart,previousRows;
        public bool CanUndo { get { return previous!=null; } }
        public int Extent {get; private set;}
        public int Count { get { return strips.Count+1; } }

        public LongShot(BitmapSource first,bool across=false)
        {
            Across=across || first.PixelHeight<96;
            breadth=Across?first.PixelHeight:first.PixelWidth;
            length=Across?first.PixelWidth:first.PixelHeight;
            if(breadth<64 || length<96) throw new ArgumentException("长截图的滚动方向至少 96 像素，另一边至少 64 像素。");
            Photos.Check(breadth,length);
            last=Pixels(first);
            Prepare();
        }

        public void SwitchDirection()
        {
            if(!CanSwitch) return;
            Across=!Across;
            int swap=breadth; breadth=length; length=swap;
            Prepare();
        }

        // Fingerprints use coordinates along/across the scroll. Pixels stay in
        // native row order, so horizontal capture never rotates a whole screen.
        void Prepare()
        {
            stride=breadth*4;
            Extent=length;
            signatures=new ulong[length*(Bands+1)]; scratch=new ulong[signatures.Length];
            Signatures(last,signatures);
        }

        byte[] Pixels(BitmapSource frame)
        {
            if(frame.PixelWidth!=(Across?length:breadth) || frame.PixelHeight!=(Across?breadth:length))
                throw new ArgumentException("截图区域发生了变化，请重新选择。");
            if (frame.Format!=PixelFormats.Bgr32) frame=new FormatConvertedBitmap(frame,PixelFormats.Bgr32,null,0);
            byte[] bytes=new byte[breadth*length*4];
            frame.CopyPixels(bytes,frame.PixelWidth*4,0);
            return bytes;
        }

        // Compare narrow bands independently so a blinking caret or scrollbar cannot
        // invalidate the entire row. Ignore the unused alpha byte of a BGR surface.
        void Signatures(byte[] data,ulong[] rows)
        {
            int edge=Math.Min(20,breadth/32);
            int rowStep=Across?4:stride, pixelStep=Across?length*4:4;
            const ulong seed=14695981039346656037UL,prime=1099511628211UL;
            for(int y=0;y<length;y++)
            {
                ulong whole=seed;
                int p=y*rowStep;
                for(int band=0;band<Bands;band++)
                {
                    // Include every pixel. A single narrow column may contain the unique row number.
                    ulong line=seed;
                    int right=band==Bands-1?breadth:(breadth-edge)*(band+1)/(Bands-1);
                    int end=y*rowStep+right*pixelStep;
                    for(;p<end;p+=pixelStep)
                        line=unchecked((line^(uint)(data[p]+(data[p+1]<<8)+(data[p+2]<<16)))*prime);
                    rows[band*length+y]=line;
                    if(band!=Bands-1) whole=unchecked((whole^line)*prime);
                }
                rows[Bands*length+y]=whole;
            }
        }

        // Only distinct row transitions vote. Repeated lines, fixed navigation and
        // large uniform backgrounds give no evidence for a direction or distance.
        int FindShift(bool whole)
        {
            int limit=length-Math.Max(24,length/5);
            var votes=new int[limit*2+1];
            var positions=new Dictionary<ulong,int>(length);
            int end=whole?signatures.Length:Bands*length;
            for(int offset=whole?Bands*length:0;offset<end;offset+=length)
            {
                positions.Clear();
                for(int i=offset+1;i<offset+length;i++)
                {
                    ulong s=signatures[i];
                    if(s==signatures[i-1]) continue;
                    positions[s]=positions.ContainsKey(s)?-1:i;
                }
                for(int i=offset+1;i<offset+length;i++)
                {
                    int before;
                    if(scratch[i]==scratch[i-1] || !positions.TryGetValue(scratch[i],out before) || before<0) continue;
                    int d=before-i;
                    if(d!=0 && Math.Abs(d)<=limit) votes[d+limit]++;
                }
            }
            int best=limit,runner=0;
            for(int i=0;i<votes.Length;i++)
            {
                if(votes[i]>votes[best]) { runner=votes[best]; best=i; }
                else runner=Math.Max(runner,votes[i]);
            }
            if(votes[best]<8 || votes[best]*3<=runner*4) return 0;
            int jump=best-limit;
            if(whole)
            {
                // A single moving sidebar over blank space can vote for an unrelated offset.
                int rows=length-Math.Abs(jump),matches=0,changed=0;
                int old=Bands*length+Math.Max(0,jump),next=Bands*length+Math.Max(0,-jump);
                for(int i=0;i<rows;i++)
                {
                    if(signatures[old+i]==scratch[old+i] || signatures[next+i]==scratch[next+i]) continue;
                    changed++;
                    if(signatures[old+i]==scratch[next+i]) matches++;
                }
                if(matches<8 || matches*4<changed*3) return 0;
            }
            return jump;
        }

        int FindSeam(int jump)
        {
            int overlap=length-jump;
            int good=0,active=0,most=0,first=overlap,lastMatch=0;
            var errors=new int[overlap];
            var prefix=new int[length+jump];
            bool unique=false,repeat=false;
            for(int band=0;band<Bands;band++)
            {
                int offset=band*length,found=0,compared=0,start=overlap,end=0;
                for(int y=1;y<overlap;y++)
                {
                    int a=offset+y+jump,b=offset+y;
                    if(signatures[a]==scratch[a] || signatures[b]==scratch[b]) continue;
                    if(signatures[a]==signatures[a-1] && scratch[b]==scratch[b-1]) continue;
                    compared++;
                    if(signatures[a]!=scratch[b]) continue;
                    start=Math.Min(start,y); end=y; found++;
                }
                // A busy sidebar should not outweigh several bands of sparse text.
                if(compared<3) continue;
                active++;
                // A matching grid with different row labels has a few matching
                // transitions. A completely independent sidebar typically has none.
                if(band!=Bands-1 && found>=3 && found*2<compared) return -1;
                if(found<3 || found*4<compared*3) continue;
                // A fixed header or an unrelated sidebar can break an otherwise exact
                // repeat. Check the moving bands individually for a unique alignment.
                if(!unique && found>=6)
                {
                    int lo=offset,hi=offset+length;
                    while(lo<hi && signatures[lo]==scratch[lo]) lo++;
                    while(hi>lo && signatures[hi-1]==scratch[hi-1]) hi--;
                    int i=lo;
                    while(i+jump<hi && signatures[i+jump]==scratch[i]) i++;
                    if(i>lo && i+jump==hi)
                    {
                        if(Ambiguous(lo,hi-lo,jump,prefix)) repeat=true;
                        else unique=true;
                    }
                }
                good++; most=Math.Max(most,found);
                first=Math.Min(first,start); lastMatch=Math.Max(lastMatch,end);
                for(int y=1;y<overlap;y++)
                    if(signatures[offset+y+jump]!=scratch[offset+y]) errors[y]++;
            }
            if((repeat && !unique) || good<2 || good*3<active*2 || most<6 || lastMatch-first<Math.Min(20,overlap/4)) return -1;

            // Prefer an exact join near the middle of the moving content. Never
            // trim material already committed by the previous join.
            int center=(first+lastMatch)/2,best=-1,cost=Int32.MaxValue;
            for(int y=Math.Max(first+2,keptStart-jump);y<=lastMatch-2;y++)
            {
                int worst=0;
                for(int k=y-2;k<=y+2;k++) worst=Math.Max(worst,errors[k]);
                int score=worst*length+Math.Abs(y-center);
                if(worst<=(good>=4?1:0) && score<cost) { best=y; cost=score; }
            }
            return best;
        }

        // Detect a second alignment in either direction. A significant matching
        // prefix and suffix of the proposed result means we cannot count the repeats.
        bool Ambiguous(int start,int count,int jump,int[] prefix)
        {
            int match=0;
            for(int i=1;i<count+jump;i++)
            {
                ulong row=i<count?signatures[start+i]:scratch[start+i-jump];
                while(match>0 && row!=signatures[start+match]) match=prefix[match-1];
                if(row==signatures[start+match]) match++;
                if(match==count) return true;
                prefix[i]=match;
            }
            if(match<12) return false;
            int transitions=0;
            for(int i=1;i<match;i++)
                if(signatures[start+i-1]!=signatures[start+i] && ++transitions>=6) return true;
            return false;
        }

        public Joined Append(BitmapSource input) { return Append(Pixels(input)); }

        // The live grabber reuses its byte buffer. Copy only when a join succeeds.
        public Joined Append(byte[] current)
        {
            if(current.Length!=last.Length) throw new ArgumentException("采样尺寸发生了变化。");
            Signatures(current,scratch);
            if(signatures.SequenceEqual(scratch)) return Joined.Still;
            int jump=FindShift(true);
            if(jump==0) jump=FindShift(false);
            if(jump==0) return Joined.Uncertain;
            if(jump<0) return Joined.Backward;
            int seam=FindSeam(jump);
            if(seam<0) return Joined.Uncertain;
            if(Extent+jump>32767 || (long)(Extent+jump)*breadth>Photos.MaxPixels) return Joined.Limit;
            int linesToKeep=seam+jump-keptStart;
            var piece=new byte[linesToKeep*stride];
            CopyBand(last,keptStart,piece,0,linesToKeep);
            var retained=previous??new byte[current.Length];
            Buffer.BlockCopy(current,0,retained,0,current.Length);
            strips.Add(piece);
            previous=last; previousStart=keptStart; previousRows=Extent;
            last=retained; keptStart=seam; Extent+=jump;
            var swap=signatures; signatures=scratch; scratch=swap;
            return Joined.Added;
        }

        public bool Undo()
        {
            if(!CanUndo) return false;
            strips.RemoveAt(strips.Count-1);
            last=previous; previous=null; keptStart=previousStart; Extent=previousRows;
            Signatures(last,signatures);
            return true;
        }

        void CopyBand(byte[] source,int start,byte[] target,int offset,int count)
        {
            if(count==0) return;
            if(!Across) { Buffer.BlockCopy(source,start*stride,target,offset*stride,count*stride); return; }
            int from=source.Length/breadth,to=target.Length/breadth;
            for(int y=0;y<breadth;y++)
                Buffer.BlockCopy(source,y*from+start*4,target,y*to+offset*4,count*4);
        }

        internal Size OutputSize { get { return Across?new Size(Extent,breadth):new Size(breadth,Extent); } }

        internal Rect DetailBounds(int maxWidth,int maxHeight,Point? focus)
        {
            var size=OutputSize;
            int w=Math.Min(maxWidth,(int)size.Width),h=Math.Min(maxHeight,(int)size.Height);
            int seam=Count==1?Extent/2:Extent-length+keptStart;
            var center=focus??(Across?new Point(seam,breadth/2):new Point(breadth/2,seam));
            return new Rect(Layout.Clamp((int)center.X-w/2,0,size.Width-w),
                Layout.Clamp((int)center.Y-h/2,0,size.Height-h),w,h);
        }

        // Sample directly from confirmed strips. Refreshing a preview never builds a full-size copy.
        public BitmapSource Preview(int maxWidth,int maxHeight,bool detail,Point? focus=null)
        {
            if(maxWidth<1 || maxHeight<1) throw new ArgumentOutOfRangeException();
            int maxAlong=Across?maxWidth:maxHeight,maxAcross=Across?maxHeight:maxWidth;
            double scale=detail?1:Math.Min(1,Math.Min((double)maxAlong/Extent,(double)maxAcross/breadth));
            int depth=Math.Min(maxAlong,Math.Max(1,(int)Math.Round(Extent*scale)));
            int span=Math.Min(maxAcross,Math.Max(1,(int)Math.Round(breadth*scale)));
            var box=detail?DetailBounds(maxWidth,maxHeight,focus):new Rect();
            int start=(int)(Across?box.X:box.Y);
            int side=(int)(Across?box.Y:box.X);
            var pixels=new int[span*depth];
            int strip=0,consumed=0;
            for(int y=0;y<depth;y++)
            {
                int row=detail?start+y:(int)((y+.5)*Extent/depth);
                while(strip<strips.Count && row>=consumed+strips[strip].Length/stride)
                    consumed+=strips[strip++].Length/stride;
                bool tail=strip==strips.Count;
                byte[] part=tail?last:strips[strip];
                int line=row-consumed+(tail?keptStart:0);
                for(int x=0;x<span;x++)
                {
                    int column=detail?side+x:(int)((x+.5)*breadth/span);
                    int offset=Across?column*(part.Length/breadth)+line*4:line*stride+column*4;
                    pixels[Across?x*depth+y:y*span+x]=BitConverter.ToInt32(part,offset);
                }
            }
            int w=Across?depth:span,h=Across?span:depth;
            var result=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,pixels,w*4);
            result.Freeze();
            return result;
        }

        public BitmapSource Result()
        {
            var data=new byte[Extent*stride];
            int offset=0;
            foreach (var strip in strips)
            {
                int span=strip.Length/stride;
                CopyBand(strip,0,data,offset,span); offset+=span;
            }
            CopyBand(last,keptStart,data,offset,length-keptStart);
            int w=Across?Extent:breadth,h=Across?breadth:Extent;
            var result=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,data,w*4);
            result.Freeze();
            return result;
        }
    }
}
