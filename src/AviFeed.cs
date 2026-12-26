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

        public static void Header(BinaryWriter b,int width,int height,int fps)
        {
            int bytes=checked(width*height*4);
            Tag(b,"RIFF",0); Tag(b,"AVI ");
            Tag(b,"LIST",292); Tag(b,"hdrl");
            Tag(b,"avih",56,1000000/fps,0,0,0x100,0,0,2,bytes,width,height,0,0,0,0);
            // First stream is top-down, 32-bit BGR. Its timebase is one video frame.
            Tag(b,"LIST",116); Tag(b,"strl");
            Tag(b,"strh",56); Tag(b,"vids"); Tag(b,"DIB ",0,0,0,1,fps,0,0,bytes,-1,0,0,width|(height<<16));
            Tag(b,"strf",40,40,width,-height,1|(32<<16),0,bytes,0,0,0,0);
            // Second stream is stereo PCM. Its timebase is one 4-byte sample frame.
            Tag(b,"LIST",92); Tag(b,"strl");
            Tag(b,"strh",56); Tag(b,"auds",0,0,0,0,1,SoundMix.Rate,0,0,8192,-1,4,0,0);
            Tag(b,"strf",16,1|(2<<16),SoundMix.Rate,SoundMix.Rate*4,4|(16<<16));
            Tag(b,"LIST",0); Tag(b,"movi");
        }

        public static void Chunk(BinaryWriter b,bool video,int bytes)
        {
            Tag(b,video?"00db":"01wb",bytes);
        }
    }
}
