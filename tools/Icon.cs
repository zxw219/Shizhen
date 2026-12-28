using System;
using System.IO;
using System.Windows.Media.Imaging;

namespace Shizhen
{
    static class IconFile
    {
        [STAThread]
        public static void Main(string[] args)
        {
            int[] sizes={16,32,48,64,128,256};
            using(var writer=new BinaryWriter(File.Create(args[0])))
            {
                writer.Write((short)0); writer.Write((short)1); writer.Write((short)sizes.Length);
                byte[][] pngs=new byte[sizes.Length][];
                int start=6+16*sizes.Length;
                for(int i=0;i<sizes.Length;i++)
                {
                    using(var stream=new MemoryStream())
                    {
                        var encoder=new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(Scenery.Logo(sizes[i])));
                        encoder.Save(stream);
                        pngs[i]=stream.ToArray();
                        if(sizes[i]==48) File.WriteAllBytes(args[1],pngs[i]);
                    }
                    writer.Write((byte)sizes[i]); writer.Write((byte)sizes[i]);
                    writer.Write((short)0); writer.Write((short)1); writer.Write((short)32);
                    writer.Write(pngs[i].Length); writer.Write(start);
                    start+=pngs[i].Length;
                }
                foreach(byte[] png in pngs) writer.Write(png);
            }
            Photos.Save(Scenery.Landscape(false,600),args[2]);
        }
    }
}
