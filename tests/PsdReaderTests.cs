using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// 独立运行。所有图层都是测试时生成的 2 × 2 像素，无需 Photoshop 或外部素材。
internal static class PsdReaderTests
{
    sealed class Layer
    {
        public readonly string Name;
        public int Left;
        public bool Hidden;
        public string Tag;
        public byte[] Alpha = { 0, 0, 255, 255, 255, 255 };
        public byte[] Red = { 0, 0, 1, 2, 3, 4 };
        public Layer(string name) { Name = name; }
    }

    static void Word(BinaryWriter w, int n)
    {
        w.Write((byte)(n >> 8));
        w.Write((byte)n);
    }

    static void Int(BinaryWriter w, int n)
    {
        Word(w, n >> 16);
        Word(w, n);
    }

    static void Block(BinaryWriter w, Action write)
    {
        long start = w.BaseStream.Position;
        Int(w, 0);
        write();
        long end = w.BaseStream.Position;
        w.BaseStream.Position = start;
        Int(w, checked((int)(end - start - 4)));
        w.BaseStream.Position = end;
    }

    static void Describe(BinaryWriter w, Layer layer)
    {
        Int(w, 0); Int(w, layer.Left); Int(w, 2); Int(w, layer.Left + 2);
        Word(w, layer.Alpha == null ? 3 : 4);
        Word(w, 0); Int(w, layer.Red.Length);
        Word(w, 1); Int(w, 6);
        Word(w, 2); Int(w, 6);
        if (layer.Alpha != null) { Word(w, -1); Int(w, layer.Alpha.Length); }
        w.Write(Encoding.ASCII.GetBytes("8BIMnorm"));
        w.Write(new byte[] { 255, 0, (byte)(layer.Hidden ? 2 : 0), 0 });
        Block(w, delegate {
            Int(w, 0); Int(w, 0); Int(w, 0); // 蒙版、混合范围和旧式图层名称
            w.Write(Encoding.ASCII.GetBytes("8BIMluni"));
            Block(w, delegate {
                Int(w, layer.Name.Length);
                w.Write(Encoding.BigEndianUnicode.GetBytes(layer.Name));
            });
            if (layer.Tag != null)
            {
                w.Write(Encoding.ASCII.GetBytes("8BIM" + layer.Tag));
                Int(w, 4);
                Int(w, 1);
            }
        });
    }

    static void WritePsd(string path, Layer[] layers)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            w.Write(Encoding.ASCII.GetBytes("8BPS"));
            Word(w, 1); w.Write(new byte[6]); Word(w, 3);
            Int(w, 2); Int(w, 2); Word(w, 8); Word(w, 3);
            Int(w, 0); Int(w, 0);
            Block(w, delegate {
                Block(w, delegate {
                    Word(w, layers.Length);
                    foreach (var layer in layers) Describe(w, layer);
                    foreach (var layer in layers)
                    {
                        w.Write(layer.Red);
                        w.Write(new byte[] { 0, 0, 5, 6, 7, 8, 0, 0, 9, 10, 11, 12 });
                        if (layer.Alpha != null) w.Write(layer.Alpha);
                    }
                    if ((w.BaseStream.Position & 1) != 0) w.Write((byte)0);
                });
                Int(w, 0);
            });
            Word(w, 0); w.Write(new byte[12]); // 未压缩合成预览
        }
    }

    static int passed;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS: " + name);
        passed++;
    }

    static void Reject<T>(string file, Layer layer, string name) where T : Exception
    {
        WritePsd(file, new[] { layer });
        try { PsdReader.Read(file); }
        catch (T) { Check(true, name); return; }
        throw new Exception("FAIL: " + name + " expected " + typeof(T).Name);
    }

    static void Test(string file)
    {
        var bottom = new Layer("底层");
        var top = new Layer("图层 3");
        WritePsd(file, new[] { bottom, new Layer("中间"), new Layer("隐藏") { Hidden = true }, top });
        Check(PsdReader.Read(file).Select(x => x.Name).SequenceEqual(new[] { "图层 3", "中间" }),
              "Unicode names, visibility and top-to-bottom order");
        Check(PsdReader.Read(file, false).Last().Name == "底层", "Keep background on request");

        WritePsd(file, new[] { bottom });
        var item = PsdReader.Read(file).Single();
        Check(item.W == 2 && item.H == 2 && item.Bgra.SequenceEqual(new byte[] {
            9,5,1,255, 10,6,2,255, 11,7,3,255, 12,8,4,255
        }), "Single opaque layer, raw channels in BGRA order");

        bottom.Alpha = null;
        WritePsd(file, new[] { bottom, top });
        Check(PsdReader.Read(file).Count == 1, "Opaque background without alpha");
        Check(PsdReader.Read(file, false).Last().Bgra[3] == 255, "Default alpha is opaque");

        bottom.Left = 1;
        WritePsd(file, new[] { bottom, top });
        Check(PsdReader.Read(file).Count == 2, "Offset bottom layer is not a background");
        bottom.Left = 0;
        // 两行 PackBits：第一行重复两个 255，第二行先跳过空指令，再复制两个字节。
        bottom.Alpha = new byte[] { 0,1, 0,2, 0,4, 255,255, 128,1,255,255 };
        WritePsd(file, new[] { bottom, top });
        Check(PsdReader.Read(file).Count == 1, "Opaque RLE background");
        bottom.Alpha[11] = 64;
        WritePsd(file, new[] { bottom, top });
        var decoded = PsdReader.Read(file);
        Check(decoded.Count == 2 && decoded[1].Bgra.SequenceEqual(new byte[] {
            9,5,1,255, 10,6,2,255, 11,7,3,255, 12,8,4,64
        }), "Translucent RLE bottom layer retains straight alpha");

        WritePsd(file, new[] { new Layer("组") { Tag = "lsct" }, top });
        Check(PsdReader.Read(file).Count == 1 && PsdReader.Read(file)[0].Name == top.Name,
              "Skip group container and keep child layer");

        foreach (string tag in new[] { "iOpa", "brit" })
            Reject<NotSupportedException>(file, new Layer("未支持") { Tag = tag }, "Unsupported " + tag);
        WritePsd(file, new[] { new Layer("矢量蒙版") { Tag = "vmsk" } });
        Check(PsdReader.Read(file).Single().Name == "矢量蒙版", "Ignore vector mask metadata and keep pixels");
        Reject<NotSupportedException>(file, new Layer("ZIP") { Red = new byte[] { 0,2,0,0 } }, "ZIP compression");
        Reject<InvalidDataException>(file, new Layer("Raw") { Red = new byte[] { 0,0,1 } }, "Truncated raw channel");
        Reject<InvalidDataException>(file, new Layer("RLE") {
            Red = new byte[] { 0,1, 0,2, 0,2, 254,0, 255,0 }
        }, "RLE run exceeds row width");
    }

    public static int Main()
    {
        string path = Path.Combine(Path.GetTempPath(), "PSTools-" + Guid.NewGuid().ToString("N") + ".psd");
        try
        {
            Test(path);
            Console.WriteLine("{0} checks passed.", passed);
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { File.Delete(path); }
    }
}
