using System;
using System.IO;
using System.Text;

namespace Shizhen
{
    // Uncompressed, interleaved AVI on FFmpeg's stdin. The outer length and sample counts
    // are unknown until EOF. No index, seeking, temporary PCM file or second pipe is needed.
    internal static class AviFeed
    {
        static void Tag(BinaryWriter output,string id,params int[] fields)
        {
            output.Write(Encoding.ASCII.GetBytes(id));
            foreach(int value in fields) output.Write(value);
        }

        public static void Header(BinaryWriter b,int width,int height,int fps,bool sound=true,bool planar=false)
        {
            int bytes=checked(planar?width*height*3/2:width*height*4);
            Tag(b,"RIFF",0); Tag(b,"AVI ");
            Tag(b,"LIST",sound?292:192); Tag(b,"hdrl");
            Tag(b,"avih",56,1000000/fps,0,0,0x100,0,0,sound?2:1,bytes,width,height,0,0,0,0);
            // The AVI timebase is one target frame. I420 is top-down even with positive height.
            Tag(b,"LIST",116); Tag(b,"strl");
            Tag(b,"strh",56); Tag(b,"vids"); Tag(b,planar?"I420":"DIB ",0,0,0,1,fps,0,0,bytes,-1,0,0,width|(height<<16));
            Tag(b,"strf",40,40,width,planar?height:-height,1|((planar?12:32)<<16),planar?0x30323449:0,bytes,0,0,0,0);
            // Second stream is stereo PCM. Its timebase is one 4-byte sample frame.
            if(sound)
            {
                Tag(b,"LIST",92); Tag(b,"strl");
                Tag(b,"strh",56); Tag(b,"auds",0,0,0,0,1,SoundMix.Rate,0,0,8192,-1,4,0,0);
                Tag(b,"strf",16,1|(2<<16),SoundMix.Rate,SoundMix.Rate*4,4|(16<<16));
            }
            Tag(b,"LIST",0); Tag(b,"movi");
        }

        public static void Chunk(BinaryWriter b,bool video,int bytes)
        {
            Tag(b,video?"00db":"01wb",bytes);
        }

        // BT.601 limited range. Average each 2x2 chroma sample before rounding.
        internal static void ToI420(byte[] src,byte[] dst,int width,int height)
        {
            int size=checked(width*height);
            if(width<2 || height<2 || (width&1)!=0 || (height&1)!=0 ||
                src.Length!=checked(size*4) || dst.Length!=size*3/2) throw new ArgumentException("I420 画面尺寸不符。");
            int jobs=Math.Min(12,Math.Min(height/2,Environment.ProcessorCount));
            System.Threading.Tasks.Parallel.For(0,jobs,i=>{
                int end=(i+1)*(height/2)/jobs;
                for(int row=i*(height/2)/jobs;row<end;row++)
                {
                    int u=size+row*(width/2),v=u+size/4;
                    int start=row*width*2,last=start+width;
                    for(int y=start;y<last;y+=2)
                    {
                        int p=y*4,q=p+width*4;
                        int b=src[p],g=src[p+1],r=src[p+2];
                        int b1=src[p+4],g1=src[p+5],r1=src[p+6];
                        int b2=src[q],g2=src[q+1],r2=src[q+2];
                        int b3=src[q+4],g3=src[q+5],r3=src[q+6];
                        dst[y]=(byte)((66*r+129*g+25*b+4224)>>8);
                        dst[y+1]=(byte)((66*r1+129*g1+25*b1+4224)>>8);
                        dst[y+width]=(byte)((66*r2+129*g2+25*b2+4224)>>8);
                        dst[y+width+1]=(byte)((66*r3+129*g3+25*b3+4224)>>8);
                        r+=r1+r2+r3; g+=g1+g2+g3; b+=b1+b2+b3;
                        dst[u++]=(byte)((-38*r-74*g+112*b+131584)>>10);
                        dst[v++]=(byte)((112*r-94*g-18*b+131584)>>10);
                    }
                }
            });
        }
    }
}
