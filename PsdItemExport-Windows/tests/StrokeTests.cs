using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

internal static class StrokeTests
{
    static int passed;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS: " + name);
        passed++;
    }

    static Item Make(int w, int h, params byte[] alpha)
    {
        var item = new Item { W=w, H=h, Bgra=new byte[w*h*4], Name="样品" };
        for (int i=0; i<alpha.Length; i++)
        {
            item.Bgra[i*4]=80;
            item.Bgra[i*4+1]=120;
            item.Bgra[i*4+2]=160;
            item.Bgra[i*4+3]=alpha[i];
        }
        return item;
    }

    // 独立用穷举计算小图上每点的覆盖率，验证距离变换和边缘采样。
    static void VerifyDistances(int radius)
    {
        var alpha = new byte[6*7];
        var random = new Random(127);
        for (int i=0; i<alpha.Length; i++)
            if (random.Next(5)==0) alpha[i]=(byte)random.Next(1,256);
        alpha[0]=23;
        alpha[alpha.Length-1]=165;
        var item = Make(6,7,alpha);
        using (var image = FastExport.Render(item,radius,Color.Black,0))
        {
            for (int y=0; y<image.Height; y++)
            for (int x=0; x<image.Width; x++)
            {
                double best=0;
                for (int i=0; i<alpha.Length; i++)
                {
                    if (alpha[i]==0) continue;
                    int dx=x-radius-i%item.W, dy=y-radius-i/item.W;
                    best=Math.Max(best,alpha[i]+255*(radius-Math.Sqrt(dx*dx+dy*dy)));
                }
                int expected=(int)Math.Round(Math.Min(255,best));
                if (expected!=image.GetPixel(x,y).A)
                    throw new Exception(String.Format("Alpha mismatch at ({0},{1}) r={2}",x,y,radius));
            }
        }
        Check(true, "Exact alpha against reference, radius "+radius);
    }

    static void Test()
    {
        var item=Make(3,3,0,0,0,0,255,0,0,0,0);
        var saved=(byte[])item.Bgra.Clone();
        var edge=Color.FromArgb(20,160,45);
        using (var image=FastExport.Render(item,2,edge,2))
        {
            Check(image.Width==9 && image.Height==9,"Trim input then add stroke and padding");
            Check(image.GetPixel(4,4).ToArgb()==Color.FromArgb(160,120,80).ToArgb(),"Opaque BGRA retained");
            Check(image.GetPixel(6,4).ToArgb()==edge.ToArgb(),"Stroke color and radius");
            Check(image.GetPixel(6,6).A>0 && image.GetPixel(6,6).A<255,"Antialiased corner");
            using (var stream=new MemoryStream())
            {
                image.Save(stream,ImageFormat.Png);
                stream.Position=0;
                using (var png=new Bitmap(stream))
                {
                    Check(png.GetPixel(4,1).A==0 && png.GetPixel(7,4).A==0 && png.GetPixel(0,8).A==0,
                        "Transparent margins survive PNG encoding");
                }
            }
        }
        Check(saved.SequenceEqual(item.Bgra),"Input pixels unchanged");
        using (var image=FastExport.Render(Make(1,1,128),1,Color.Black,0))
        {
            Check(image.GetPixel(0,1).A==128,"Partial edge alpha");
            var center=image.GetPixel(1,1);
            Check(center.A==255 && center.R>80 && center.R<160,"Linear-light antialiasing");
        }
        using (var image=FastExport.Render(Make(1,1,255),64,Color.White,128))
            Check(image.Width==385 && image.GetPixel(128,192).A==255 && image.GetPixel(127,192).A==0,
                "Maximum radius and padding");
        bool rejected=false;
        try { using (FastExport.Render(Make(1,1,0),2,Color.Black,2)) {} }
        catch (InvalidDataException) { rejected=true; }
        Check(rejected,"Fully transparent layer rejected");
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Check(FastExport.UniqueName("图/层",names)=="图_层.png" &&
              FastExport.UniqueName("图:层",names)=="图_层_2.png","No collision after sanitization");
        Check(FastExport.UniqueName("NUL",names)=="_NUL.png" &&
              FastExport.UniqueName("nul",names)=="_nul_2.png","Windows reserved names");
        foreach (int radius in new[] {1,2,3,7,64}) VerifyDistances(radius);
    }

    public static int Main()
    {
        try
        {
            Test();
            Console.WriteLine("{0} stroke checks passed.",passed);
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
