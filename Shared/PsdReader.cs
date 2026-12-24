using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

public class Item
{
    public string Name;
    public int W,H,X,Y;
    public byte[] Bgra;
}

// 专用读取器。直接解码 PSD 已渲染的图层通道，略过嵌入对象、旧描边和合成预览。
public static class PsdReader
{
    private sealed class Record
    {
        public Item Item = new Item();
        public int[] Channel, Size;
        public int Top, Left;
        public bool Skip;
    }
    static int U16(BinaryReader r) { return (r.ReadByte()<<8) | r.ReadByte(); }
    static int I32(BinaryReader r) { return (U16(r)<<16) | U16(r); }
    static long End(BinaryReader r, long limit)
    {
        int size=I32(r);
        long end=r.BaseStream.Position+size;
        if (size<0 || end>limit) throw new InvalidDataException("PSD 分段长度无效。");
        return end;
    }
    static Record Layer(BinaryReader r, long limit)
    {
        Stream s=r.BaseStream;
        var rec=new Record();
        Item it=rec.Item;
        int top=I32(r), left=I32(r);
        rec.Top=top;
        rec.Left=left;
        it.H=checked(I32(r)-top);
        it.W=checked(I32(r)-left);
        if(it.H<0 || it.W<0) throw new InvalidDataException("图层边界无效。");
        int count=U16(r);
        rec.Channel=new int[count];
        rec.Size=new int[count];
        for(int i=0;i<count;i++)
        {
            rec.Channel[i]=unchecked((short)U16(r));
            rec.Size[i]=I32(r);
        }
        if (I32(r)!=0x3842494d) throw new InvalidDataException("PSD 图层标志无效。");
        int blend=I32(r), opacity=r.ReadByte(), clip=r.ReadByte();
        rec.Skip=(r.ReadByte() & 2)!=0;
        r.ReadByte();
        long end=End(r,limit);
        int mask=I32(r);
        if(mask<0 || s.Position+mask>end) throw new InvalidDataException("蒙版数据错误。");
        s.Position+=mask;
        s.Position=End(r,end); // blending ranges
        int n=r.ReadByte();
        it.Name=Encoding.Default.GetString(r.ReadBytes(n));
        s.Position+=(3-n)&3;
        string unsupported=null;
        bool group=false;
        while(s.Position+12<=end)
        {
            int sig=I32(r), key=I32(r);
            if(sig!=0x3842494d && sig!=0x38423634) throw new InvalidDataException("PSD 图层附加信息无效。");
            long block=End(r,end);
            if(key==0x6c756e69) // luni
            {
                int len=checked(2*I32(r));
                if(len<0 || s.Position+len>block) throw new InvalidDataException("PSD 图层名无效。");
                it.Name=Encoding.BigEndianUnicode.GetString(r.ReadBytes(len)).TrimEnd('\0');
            }
            // 分组记录自身没有可导出的像素。跳过容器，继续读取其中的普通图层。
            if(key==0x6c736374 || key==0x6c73646b) group=true;
            if(key==0x694f7061) // iOpa
            {
                if(s.Position>=block) throw new InvalidDataException("填充不透明度数据无效。");
                if(r.ReadByte()!=255) unsupported="填充不透明度非 100%";
            }
            string tag=new string(new[]{(char)(key>>24),(char)((key>>16)&255),(char)((key>>8)&255),(char)(key&255)});
            switch(tag)
            {
                case "brit": case "levl": case "curv": case "expA": case "vibA":
                case "hue ": case "hue2": case "blnc": case "blwh": case "phfl":
                case "mixr": case "clrL": case "nvrt": case "post": case "thrs":
                case "grdm": case "selc": unsupported="调整图层"; break;
                case "SoCo": case "PtFl": case "GdFl": unsupported="填充图层"; break;
                // Photoshop 形状/矢量蒙版通常同时保存了可读取的栅格通道。
                // 读取这些像素即可导出，忽略附加的矢量描述，避免阻断整份 PSD。
            }
            s.Position=block;
        }
        s.Position=end;
        rec.Skip|=group;
        if(!rec.Skip && unsupported!=null) throw new NotSupportedException("请先栅格化或隐藏该图层（"+unsupported+"）：" + it.Name);
        rec.Skip|=it.W==0 || it.H==0;
        if(!rec.Skip && (mask!=0 || clip!=0 || opacity!=255 || blend!=0x6e6f726d))
            throw new NotSupportedException("请先处理蒙版、剪贴、透明度或混合模式：" + it.Name);
        return rec;
    }
    // 未分配输出时只探测透明通道，可跳过整张不透明背景的像素分配。
    static bool Unpack(Item it, int channel, byte[] src)
    {
        int mode=(src[0]<<8)|src[1], offset=2-channel;
        byte[] dst=it.Bgra;
        if(mode==0)
        {
            if(src.Length!=it.W*it.H+2) throw new InvalidDataException("原始通道长度无效。");
            if(dst==null)
            {
                for(int j=2;j<src.Length;j++) if(src[j]!=255) return false;
            }
            else for(int j=2;j<src.Length;j++,offset+=4) dst[offset]=src[j];
            return true;
        }
        if(mode!=1) throw new NotSupportedException("仅支持 Raw 和 RLE 图层压缩。");
        // PackBits，每行单独编码。直接写入 BGRA 像素，保留非预乘通道。
        int p=2+it.H*2;
        if(p>src.Length) throw new InvalidDataException("RLE 行表不完整。");
        for(int y=0;y<it.H;y++)
        {
            int end=p+(src[2+2*y]<<8)+src[3+2*y], remaining=it.W;
            if(end>src.Length) throw new InvalidDataException("RLE 行超长。");
            while(p<end)
            {
                int code=src[p++];
                if(code==128) continue;
                int n=code<128 ? code+1 : 257-code;
                remaining-=n;
                if(remaining<0 || p+(code<128 ? n : 1)>end) throw new InvalidDataException("RLE 数据错误。");
                if(code<128)
                {
                    if(dst==null)
                    {
                        for(int i=0;i<n;i++) if(src[p++]!=255) return false;
                    }
                    else for(int i=0;i<n;i++,offset+=4) dst[offset]=src[p++];
                }
                else
                {
                    byte value=src[p++];
                    if(dst==null)
                    {
                        if(value!=255) return false;
                    }
                    else for(int i=0;i<n;i++,offset+=4) dst[offset]=value;
                }
            }
            if(remaining!=0) throw new InvalidDataException("RLE 行不完整。");
        }
        return true;
    }
    static bool IsOpaque(BinaryReader r, Record rec, long limit)
    {
        long start=r.BaseStream.Position;
        long pos=start;
        for(int i=0;i<rec.Channel.Length;i++)
        {
            int len=rec.Size[i];
            if(len<2 || pos+len>limit) throw new InvalidDataException("无效背景通道长度。");
            if(rec.Channel[i]==-1)
            {
                r.BaseStream.Position=pos;
                byte[] alpha=r.ReadBytes(len);
                r.BaseStream.Position=start;
                return Unpack(rec.Item,-1,alpha);
            }
            pos+=len;
        }
        return true;
    }
    public static List<Item> Read(string path) { return Read(path,true); }
    public static List<Item> Read(string path, bool skipBackground)
    {
        using(var s=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536))
        using(var r=new BinaryReader(s))
        {
            if(I32(r)!=0x38425053 || U16(r)!=1) throw new InvalidDataException("请选择 PSD 文件。");
            s.Position=14;
            int height=I32(r), width=I32(r);
            if(width<=0 || height<=0) throw new InvalidDataException("画布尺寸无效。");
            if(U16(r)!=8 || U16(r)!=3) throw new NotSupportedException("仅支持 RGB 8 位 PSD。");
            s.Position=End(r,s.Length);
            s.Position=End(r,s.Length);
            long layers=End(r,s.Length);
            if(s.Position==layers) throw new InvalidDataException("PSD 无图层。");
            long limit=End(r,layers);
            if(s.Position==limit) throw new InvalidDataException("PSD 图层数据为空。");
            int count=Math.Abs((int)unchecked((short)U16(r)));
            var records=new Record[count];
            for(int i=0;i<count;i++) records[i]=Layer(r,limit);
            if(skipBackground && count>1 && !records[0].Skip)
            {
                Record bottom=records[0];
                if(bottom.Top<=0 && bottom.Left<=0 &&
                   bottom.Top+bottom.Item.H>=height && bottom.Left+bottom.Item.W>=width)
                    bottom.Skip=IsOpaque(r,bottom,limit);
            }
            var items=new List<Item>(count);
            foreach(Record rec in records)
            {
                Item it=rec.Item;
                if(!rec.Skip) it.Bgra=new byte[checked(it.W*it.H*4)];
                int channels=0;
                for(int j=0;j<rec.Channel.Length;j++)
                {
                    int len=rec.Size[j], id=rec.Channel[j];
                    if(len<0 || s.Position+len>limit) throw new InvalidDataException("无效通道长度。");
                    if(rec.Skip || id<-1 || id>2) { s.Position+=len; continue; }
                    if(len<2) throw new InvalidDataException("通道数据为空。");
                    Unpack(it,id,r.ReadBytes(len));
                    channels|=1<<(id+1);
                }
                if(rec.Skip) continue;
                if((channels&14)!=14) throw new InvalidDataException("缺少 RGB 通道：" + it.Name);
                if((channels&1)==0) for(int k=3;k<it.Bgra.Length;k+=4) it.Bgra[k]=255;
                items.Add(it);
            }
            items.Reverse();
            return items;
        }
    }
}
