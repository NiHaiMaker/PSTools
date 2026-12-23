using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

internal static class FastExport
{
    struct Sample
    {
        public int X, Y, Bias;
    }

    // 每个非透明像素对外扩轮廓的贡献为 alpha + 255 * (半径 - 欧氏距离)。
    // 距离 <= r-1 必为不透明，距离 >= r+1 无贡献，只为中间的窄环做精确采样。
    static Sample[] EdgeSamples(int radius)
    {
        var samples = new List<Sample>();
        for (int y = -radius; y <= radius; y++)
        for (int x = -radius; x <= radius; x++)
        {
            double delta = radius - Math.Sqrt(x*x + y*y);
            if (delta > -1 && delta < 1)
                samples.Add(new Sample { X = x, Y = y, Bias = (int)Math.Round(delta * 255) });
        }
        return samples.OrderByDescending(s => s.Bias).ToArray();
    }

    // 先求每行到最近非透明像素的水平距离平方，再按列求抛物线下包络，
    // 得到每点的二维距离平方。超过描边范围的距离可截断，避免按半径平方扫描。
    static int[] DistanceField(byte[] pixels, int w, int h, int radius)
    {
        var field = new int[checked(w*h)];
        int limit = radius+1;
        for (int y = 0; y < h; y++)
        {
            int start = y*w, end = start+w, d = limit;
            for (int i = start; i < end; i++)
            {
                d = pixels[4*i+3] != 0 ? 0 : Math.Min(limit, d+1);
                field[i] = d*d;
            }
            d = limit;
            for (int i = end-1; i >= start; i--)
            {
                d = pixels[4*i+3] != 0 ? 0 : Math.Min(limit, d+1);
                field[i] = Math.Min(field[i], d*d);
            }
        }
        int[] rows = new int[h], cost = new int[h];
        double[] cuts = new double[h];
        for (int x = 0; x < w; x++)
        {
            int k = 0;
            rows[0] = 0;
            cost[0] = field[x];
            cuts[0] = double.NegativeInfinity;
            for (int y = 1; y < h; y++)
            {
                cost[y] = field[y*w+x];
                double cut;
                while (true)
                {
                    int prev = rows[k];
                    cut = (y + prev + (double)(cost[y]-cost[prev]) / (y-prev)) / 2;
                    if (cut > cuts[k]) break;
                    k--;
                }
                rows[++k] = y;
                cuts[k] = cut;
            }
            int last = k;
            k = 0;
            for (int y = 0; y < h; y++)
            {
                while (k < last && cuts[k+1] <= y) k++;
                int dy = y-rows[k];
                field[y*w+x] = cost[rows[k]] + dy*dy;
            }
        }
        return field;
    }

    // 在线性光空间混合抗锯齿边缘，避免深色描边产生脏边。
    static double Linear(int value)
    {
        double c = value/255.0;
        return c <= 0.04045 ? c/12.92 : Math.Pow((c+0.055)/1.055, 2.4);
    }

    static byte Blend(byte value, int alpha, double background)
    {
        double c = (Linear(value)*alpha + background*(255-alpha))/255;
        return (byte)Math.Round(255*(c <= 0.0031308 ? 12.92*c : 1.055*Math.Pow(c, 1.0/2.4)-0.055));
    }

    internal static Bitmap Render(Item item, int radius, Color color, int pad)
    {
        return Render(item, radius, color, pad, EdgeSamples(radius));
    }

    static Bitmap Render(Item item, int radius, Color color, int pad, Sample[] samples)
    {
        int l=item.W, r=-1, t=item.H, b=-1;
        for (int y=0; y<item.H; y++)
        for (int x=0; x<item.W; x++)
        {
            if (item.Bgra[(y*item.W+x)*4+3] == 0) continue;
            if (x<l) l=x;
            if (x>r) r=x;
            if (y<t) t=y;
            if (y>b) b=y;
        }
        if (r<0) throw new InvalidDataException("图层完全透明：" + item.Name);
        int w=r-l+1+radius*2, h=b-t+1+radius*2;
        byte[] dst = new byte[checked(4*w*h)];
        for (int y=t; y<=b; y++)
            Buffer.BlockCopy(item.Bgra, 4*(y*item.W+l), dst, 4*((y-t+radius)*w+radius), 4*(r-l+1));

        int[] distance = DistanceField(dst,w,h,radius);
        int core = (radius-1)*(radius-1), outside = (radius+1)*(radius+1);
        double blue = Linear(color.B), green = Linear(color.G), red = Linear(color.R);
        for (int i=0; i<distance.Length; i++)
        {
            int p=4*i, alpha=dst[p+3];
            if (alpha==255 || distance[i]>=outside) continue;
            if (alpha>0)
            {
                dst[p]=Blend(dst[p],alpha,blue);
                dst[p+1]=Blend(dst[p+1],alpha,green);
                dst[p+2]=Blend(dst[p+2],alpha,red);
                dst[p+3]=255;
                continue;
            }
            int coverage=255;
            if (distance[i]>core)
            {
                coverage=0;
                int x=i%w+l-radius, y=i/w+t-radius;
                foreach (var s in samples)
                {
                    if (255+s.Bias<=coverage) break;
                    int sx=x+s.X, sy=y+s.Y;
                    if ((uint)sx >= item.W || (uint)sy >= item.H) continue;
                    int a=item.Bgra[(sy*item.W+sx)*4+3];
                    if (a>0) coverage=Math.Max(coverage, a+s.Bias);
                    if (coverage>=255) break;
                }
            }
            dst[p]=color.B;
            dst[p+1]=color.G;
            dst[p+2]=color.R;
            dst[p+3]=(byte)Math.Min(coverage,255);
        }

        Bitmap image = new Bitmap(w+pad*2,h+pad*2,PixelFormat.Format32bppArgb);
        try
        {
            var data = image.LockBits(new Rectangle(pad,pad,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            try
            {
                for (int y=0; y<h; y++)
                    Marshal.Copy(dst,4*y*w,IntPtr.Add(data.Scan0,y*data.Stride),4*w);
            }
            finally { image.UnlockBits(data); }
            return image;
        }
        catch { image.Dispose(); throw; }
    }

    internal static string UniqueName(string layer, HashSet<string> used)
    {
        string original = Regex.Replace(layer, @"[\\/:*?""<>|\x00-\x1f]", "_").TrimEnd(' ','.');
        if (original.Length==0) original="物品";
        if (Regex.IsMatch(original, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", RegexOptions.IgnoreCase))
            original="_"+original;
        string result=original;
        for (int j=2; !used.Add(result); j++) result=original+"_"+j;
        return result+".png";
    }

    public static string Export(string source,int size,string rgb,int pad,bool first,bool skip,Action<string> report)
    {
        if (size<1 || size>64 || pad<0 || pad>128 || !Regex.IsMatch(rgb,@"\A[0-9a-fA-F]{6}\z"))
            throw new ArgumentException("请检查描边和留白参数。");
        var color=ColorTranslator.FromHtml("#"+rgb);
        var samples=EdgeSamples(size);
        Stopwatch sw=Stopwatch.StartNew();
        Action<string> status = msg => report(sw.Elapsed.TotalSeconds.ToString("0.0")+" 秒    "+msg);
        status("正在读取 PSD…");
        var items=PsdReader.Read(source,skip);
        if (items.Count==0) throw new InvalidDataException("没有可见物品。");
        if (first) items=items.Take(1).ToList();

        string stem=Path.Combine(Path.GetDirectoryName(source),Path.GetFileNameWithoutExtension(source)+
            "_"+(first?"试导出_":"快速PNG_")+size+"px_"+rgb+"_留白"+pad);
        string dest=stem;
        for (int j=2; Directory.Exists(dest)||File.Exists(dest); j++) dest=stem+"_"+j;
        Directory.CreateDirectory(dest);
        var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] files=items.Select(item => Path.Combine(dest,UniqueName(item.Name,used))).ToArray();
        status("正在描边并导出 "+items.Count+" 张 PNG…");
        Parallel.For(0,items.Count,new ParallelOptions { MaxDegreeOfParallelism=6 },i =>
        {
            using (Bitmap image=Render(items[i],size,color,pad,samples))
            using (var stream=new FileStream(files[i],FileMode.CreateNew,FileAccess.Write,FileShare.None))
                image.Save(stream,ImageFormat.Png);
        });
        status("完成 "+items.Count+" 张");
        return dest;
    }
}
