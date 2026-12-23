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

    internal static Bitmap Render(Item item, int radius, Color color, int pad,
        int canvasWidth=0, int canvasHeight=0, int fit=0)
    {
        Validate(radius,pad,canvasWidth,canvasHeight,fit);
        return Render(item, radius, color, pad, EdgeSamples(radius),canvasWidth,canvasHeight,fit);
    }

    static Bitmap Render(Item item, int radius, Color color, int pad, Sample[] samples,
        int canvasWidth, int canvasHeight, int fit)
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

        if (radius!=0) Stroke(item,radius,color,samples,dst,w,h,l,t);
        return Place(dst,w,h,pad,canvasWidth,canvasHeight,fit);
    }

    static void Stroke(Item item, int radius, Color color, Sample[] samples, byte[] dst, int w, int h, int l, int t)
    {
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
    }

    static void Validate(int radius, int pad, int canvasWidth, int canvasHeight, int fit)
    {
        if (radius<0 || radius>64 || pad<0 || pad>128)
            throw new ArgumentException("请检查描边和留白参数。");
        if (canvasWidth==0 && canvasHeight==0) return;
        if (canvasWidth<1 || canvasWidth>8192 || canvasHeight<1 || canvasHeight>8192)
            throw new ArgumentException("固定画布的宽、高须在 1 到 8192 像素之间。");
        if (2*pad>=canvasWidth || 2*pad>=canvasHeight)
            throw new ArgumentException("两侧留白之和必须小于画布宽度和高度。");
        if (fit<0 || fit>2) throw new ArgumentException("请选择有效的画布适配方式。");
    }

    // 缩小时按像素的覆盖面积取样，放大时使用双线性插值。边界向内钳制。
    struct Span
    {
        public int First, Last;
        public double Left, Right;
        public double Weight(int i) { return Math.Min(Right,i+1)-Math.Max(Left,i); }
    }

    static Span[] Filters(int src, int dst)
    {
        var result = new Span[dst];
        double step = (double)src/dst, window = Math.Max(1,step);
        for (int j=0; j<dst; j++)
        {
            double left=Math.Max(0, Math.Min(src-window, (j+0.5)*step-window/2));
            double right=Math.Min(src,left+window);
            result[j]=new Span { First=(int)left, Last=(int)Math.Ceiling(right)-1, Left=left, Right=right };
        }
        return result;
    }

    static void Resize(byte[] src, int w, int h, BitmapData target)
    {
        Span[] xs=Filters(w,target.Width), ys=Filters(h,target.Height);
        var row=new byte[target.Width*4];
        for (int y=0; y<target.Height; y++)
        {
            var fy=ys[y];
            for (int x=0; x<target.Width; x++)
            {
                var fx=xs[x];
                double a=0, b=0, g=0, r=0;
                // 先用透明度加权颜色，最后还原为直通 Alpha，透明像素的底色不会污染轮廓。
                for (int j=fy.First; j<=fy.Last; j++)
                {
                    double weight=fy.Weight(j);
                    for (int i=fx.First; i<=fx.Last; i++)
                    {
                        int p=(j*w+i)*4;
                        double alpha=weight*fx.Weight(i)*src[p+3];
                        a+=alpha;
                        b+=alpha*src[p];
                        g+=alpha*src[p+1];
                        r+=alpha*src[p+2];
                    }
                }
                int pos=4*x;
                row[pos+3]=(byte)Math.Round(a/((fy.Right-fy.Left)*(fx.Right-fx.Left)));
                row[pos]=a>0 ? (byte)Math.Round(b/a) : (byte)0;
                row[pos+1]=a>0 ? (byte)Math.Round(g/a) : (byte)0;
                row[pos+2]=a>0 ? (byte)Math.Round(r/a) : (byte)0;
            }
            Marshal.Copy(row,0,IntPtr.Add(target.Scan0,y*target.Stride),row.Length);
        }
    }

    static Bitmap Place(byte[] pixels, int w, int h, int pad, int canvasWidth, int canvasHeight, int fit)
    {
        int width=canvasWidth==0 ? w+2*pad : canvasWidth;
        int height=canvasHeight==0 ? h+2*pad : canvasHeight;
        int availableW=width-2*pad, availableH=height-2*pad;
        double scale=Math.Min((double)availableW/w,(double)availableH/h);
        if (fit==0) scale=Math.Min(1,scale);
        int dw=fit==2 ? Math.Min(w,availableW) : Math.Max(1,(int)Math.Round(w*scale));
        int dh=fit==2 ? Math.Min(h,availableH) : Math.Max(1,(int)Math.Round(h*scale));
        var rect=new Rectangle((width-dw)/2,(height-dh)/2,dw,dh);
        Bitmap image = new Bitmap(width,height,PixelFormat.Format32bppArgb);
        try
        {
            var data = image.LockBits(rect,ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            try
            {
                if (fit==2 || (dw==w && dh==h))
                {
                    int start=((h-dh)/2)*w+(w-dw)/2;
                    for (int y=0; y<dh; y++)
                        Marshal.Copy(pixels,4*(start+y*w),IntPtr.Add(data.Scan0,y*data.Stride),4*dw);
                }
                else Resize(pixels,w,h,data);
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

    public const int Overwrite = 1, NewFolder = 2;

    // 先在目标目录写完 PNG，再替换已确认的文件。新出现的未确认文件由 Move 拒绝覆盖。
    static void SavePng(Bitmap image, string path, bool replace)
    {
        string tmp = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + ".tmp");
        try {
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                image.Save(stream, ImageFormat.Png);
            if (replace && File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        } finally {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    public static string Export(string source,int size,string rgb,int pad,bool first,bool skip,Action<string> report,
        int canvasWidth=0, int canvasHeight=0, int fit=0, string outputRoot=null,
        bool createFolder=false, Func<string,string[],int> confirm=null)
    {
        Validate(size,pad,canvasWidth,canvasHeight,fit);
        if (size>0 && !Regex.IsMatch(rgb ?? "",@"\A[0-9a-fA-F]{6}\z"))
            throw new ArgumentException("请输入六位十六进制描边颜色。");
        var color=size==0 ? Color.Empty : ColorTranslator.FromHtml("#"+rgb);
        var samples=EdgeSamples(size);
        Stopwatch sw=Stopwatch.StartNew();
        Action<string> status = msg => report(sw.Elapsed.TotalSeconds.ToString("0.0")+" 秒    "+msg);
        status("正在读取 PSD…");
        var items=PsdReader.Read(source,skip);
        if (items.Count==0) throw new InvalidDataException("没有可见物品。");
        if (first) items=items.Take(1).ToList();

        string parent = Path.GetFullPath(string.IsNullOrWhiteSpace(outputRoot)
            ? Path.GetDirectoryName(Path.GetFullPath(source)) : outputRoot);
        if (!Directory.Exists(parent)) throw new DirectoryNotFoundException("输出目录不存在：" + parent);

        // 先确定整批文件名，取消时还没有创建文件或子目录。
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] names = items.Select(item => UniqueName(item.Name, used)).ToArray();
        var approved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!createFolder) {
            string[] existing = names.Where(name => File.Exists(Path.Combine(parent, name))).ToArray();
            if (existing.Length > 0) {
                int choice = confirm == null ? 0 : confirm(parent, existing);
                if (choice == Overwrite) approved.UnionWith(existing);
                else if (choice == NewFolder) createFolder = true;
                else return null;
            }
        }

        string dest = parent;
        if (createFolder) {
            string style = size == 0 ? "无描边" : size + "px_" + rgb;
            string canvas = canvasWidth == 0 ? "" : "_" + canvasWidth + "x" + canvasHeight;
            string stem = Path.Combine(parent, Path.GetFileNameWithoutExtension(source) +
                "_" + (first ? "试导出_" : "快速PNG_") + style + "_留白" + pad + canvas);
            dest = stem;
            for (int j = 2; Directory.Exists(dest) || File.Exists(dest); j++) dest = stem + "_" + j;
            Directory.CreateDirectory(dest);
        }
        status("正在导出 "+items.Count+" 张 PNG…");
        // 按最大图层和目标画布估算工作内存，避免 8K 画布同时分配多张大图。
        long maxPixels=items.Max(it => (long)(it.W+2*size)*(it.H+2*size));
        long target=canvasWidth==0 ? maxPixels : (long)canvasWidth*canvasHeight;
        long peak=maxPixels*8 + target*8;
        int workers=(int)Math.Max(1,Math.Min(6,(512L*1024*1024)/peak));
        Parallel.For(0,items.Count,new ParallelOptions { MaxDegreeOfParallelism=workers },i =>
        {
            using (Bitmap image=Render(items[i],size,color,pad,samples,canvasWidth,canvasHeight,fit))
                SavePng(image, Path.Combine(dest, names[i]), approved.Contains(names[i]));
        });
        status("完成 "+items.Count+" 张");
        return dest;
    }
}
