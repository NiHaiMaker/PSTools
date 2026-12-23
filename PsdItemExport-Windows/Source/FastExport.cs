using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Globalization;

class FastExport {
    static string root = AppDomain.CurrentDomain.BaseDirectory;
    const PixelFormat rgba = PixelFormat.Format32bppArgb;
    static string JsPath(string file) {
        return "\"" + file.Replace("\\","/").Replace("\"","\\\"") + "\"";
    }
    static void Render(string input, string output, int width, string rgb) {
        string code = @"(function(){
            var c = charIDToTypeID;
            function stroke(width, rgb) {
                var setting = new ActionDescriptor(), ref = new ActionReference();
                ref.putProperty(c(""Prpr""), c(""Lefx""));
                ref.putEnumerated(c(""Lyr ""), c(""Ordn""), c(""Trgt""));
                setting.putReference(c(""null""), ref);
                var fx = new ActionDescriptor(), edge = new ActionDescriptor(), color = new ActionDescriptor();
                fx.putUnitDouble(c(""Scl ""), c(""#Prc""), 100);
                edge.putBoolean(c(""enab""), true);
                edge.putEnumerated(c(""Styl""), c(""FStl""), c(""OutF""));
                edge.putEnumerated(c(""PntT""), c(""FrFl""), c(""SClr""));
                edge.putEnumerated(c(""Md  ""), c(""BlnM""), c(""Nrml""));
                edge.putUnitDouble(c(""Opct""), c(""#Prc""), 100);
                edge.putUnitDouble(c(""Sz  ""), c(""#Pxl""), width);
                color.putDouble(c(""Rd  ""), parseInt(rgb.substr(0, 2), 16));
                color.putDouble(c(""Grn ""), parseInt(rgb.substr(2, 2), 16));
                color.putDouble(c(""Bl  ""), parseInt(rgb.substr(4, 2), 16));
                edge.putObject(c(""Clr ""), c(""RGBC""), color);
                fx.putObject(c(""FrFX""), c(""FrFX""), edge);
                setting.putObject(c(""T   ""), c(""Lefx""), fx);
                executeAction(c(""setd""), setting, DialogModes.NO);
            }

            var old=app.displayDialogs, previous=app.documents.length ? app.activeDocument : null, d=null;
            try {
                app.displayDialogs=DialogModes.NO;
                d=app.open(new File(" + JsPath(input) + @"));
                if(d.colorProfileType==ColorProfile.NONE || d.colorProfileName!='sRGB IEC61966-2.1')
                    d.colorProfileName='sRGB IEC61966-2.1';
                var original=d.activeLayer;
                d.artLayers.add();
                d.activeLayer=original;
                stroke(" + width + ",'" + rgb + @"');
                d.mergeVisibleLayers();
                var png=new PNGSaveOptions();
                png.interlaced=false;
                png.compression=1;
                d.saveAs(new File(" + JsPath(output) + @"),png,true,Extension.LOWERCASE);
                return 'OK';
            } catch(e) {return 'Photoshop '+e.line+' '+e.message;}
            finally {
                try { if(d) d.close(SaveOptions.DONOTSAVECHANGES); }
                finally {app.displayDialogs=old; if(previous) app.activeDocument=previous;}
            }
        })()";
        Type t=Type.GetTypeFromProgID("Photoshop.Application", true);
        object ps=Activator.CreateInstance(t);
        try {
            object result=null;
            for (int attempt=0;;attempt++) {
                try {
                    result=t.InvokeMember("DoJavaScript", BindingFlags.InvokeMethod | BindingFlags.OptionalParamBinding, null, ps, new object[]{code,Type.Missing,Type.Missing}); break;
                } catch (Exception ex) {
                    if (attempt>=12 || ex.GetBaseException().HResult!=unchecked((int)0x8001010A)) throw;
                    Thread.Sleep(400);
                }
            }
            if(Convert.ToString(result)!="OK" || !File.Exists(output)) throw new Exception(Convert.ToString(result));
        } finally { Marshal.ReleaseComObject(ps); }
    }
    static void WritePng(string path, byte[] buffer,int offset,int stride,int w,int h) {
        using (Bitmap image=new Bitmap(w,h,rgba)) {
            BitmapData data=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,rgba);
            try {
                for(int i=0;i<h;i++) Marshal.Copy(buffer,offset+i*stride,IntPtr.Add(data.Scan0,i*data.Stride),w*4);
            } finally {image.UnlockBits(data);}
            image.Save(path,ImageFormat.Png);
        }
    }
    static byte[] ReadPng(string file,int w,int h) {
        using(Bitmap image=new Bitmap(file)) {
            if(image.Width!=w || image.Height!=h) throw new Exception("Photoshop 返回的图集尺寸异常。");
            byte[] pixels=new byte[checked(w*h*4)];
            BitmapData data=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,rgba);
            try {
                for(int i=0;i<h;i++) Marshal.Copy(IntPtr.Add(data.Scan0,i*data.Stride),pixels,i*w*4,w*4);
            } finally {image.UnlockBits(data);}
            return pixels;
        }
    }
    static void Split(Item item,byte[] atlas,int stride,int gap,int pad,string file) {
        int x=item.X-gap,y=item.Y-gap,w=item.W+2*gap,h=item.H+2*gap;
        int l=w,r=-1,t=h,b=-1;
        for(int j=0;j<h;j++) {
            int pos=(y+j)*stride+4*x+3;
            for(int i=0;i<w;i++,pos+=4) {
                if(atlas[pos]==0) continue;
                if(i<l)l=i; if(i>r)r=i; if(j<t)t=j; if(j>b)b=j;
            }
        }
        if(r<0 || l==0 || t==0 || r==w-1 || b==h-1) throw new Exception("请检查透明范围：" + item.Name);
        int ww=r-l+1,hh=b-t+1,dw=ww+2*pad,dh=hh+2*pad;
        byte[] dst=new byte[dw*dh*4];
        for(int j=0;j<hh;j++)
            Buffer.BlockCopy(atlas,(y+t+j)*stride+(x+l)*4,dst,((pad+j)*dw+pad)*4,ww*4);
        WritePng(file,dst,0,4*dw,dw,dh);
    }
    static string Export(string source,int size,string rgb,int pad,bool first,bool skip,Action<string> report) {
        if(size<1 || size>64 || pad<0 || pad>128 || !Regex.IsMatch(rgb,@"\A[0-9a-fA-F]{6}\z")) throw new Exception("请检查描边和留白参数。");
        Stopwatch sw=Stopwatch.StartNew();
        Action<string> status = msg => report(sw.Elapsed.TotalSeconds.ToString("0.0")+" 秒    "+msg);
        string dir=Path.GetDirectoryName(source);
        status("正在读取 PSD…");
        var items=PsdReader.Read(source,skip);
        if(items.Count==0) throw new Exception("没有可见物品。");
        if(first) items=items.Take(1).ToList();
        int gap=size+8;
        int maxW=Math.Max(items.Max(i=>i.W)+2*gap,Math.Min(4096,items.Sum(i=>i.W+2*gap)));
        int x=0,y=0,line=0;
        foreach(Item item in items.OrderByDescending(i=>i.H)) {
            int wi=item.W+2*gap,hi=item.H+2*gap;
            if(wi>maxW) throw new Exception("物品宽度超出图集范围："+item.Name);
            if(x+wi>maxW){x=0;y+=line;line=0;}
            item.X=x+gap;item.Y=y+gap;x+=wi;line=Math.Max(line,hi);
        }
        int maxH=y+line;
        if(maxH>16000 || maxW>16000 || ((long)maxH*maxW)>105000000) throw new Exception("图集过大，请检查 PSD 或缩小描边。");
        string tmp=Path.Combine(Path.GetTempPath(),"ItemExport_"+Guid.NewGuid().ToString("N"));
        string input=Path.Combine(tmp,"items.png"), output=Path.Combine(tmp,"render.png");
        Directory.CreateDirectory(tmp);
        try {
            status("打包 "+items.Count+" 件物品  "+maxW+" × "+maxH);
            byte[] pixels=new byte[checked(maxW*maxH*4)];
            foreach(Item item in items) {
                for(int i=0;i<item.H;i++)
                    Buffer.BlockCopy(item.Bgra,4*i*item.W,pixels,4*((item.Y+i)*maxW+item.X),4*item.W);
                item.Bgra=null;
            }
            WritePng(input,pixels,0,maxW*4,maxW,maxH);
            status("正在调用 Photoshop 统一描边…");
            Render(input,output,size,rgb);
            status("读取描边结果…");
            pixels=ReadPng(output,maxW,maxH);
            string stem=Path.Combine(dir,Path.GetFileNameWithoutExtension(source)+"_"+(first?"试导出_":"快速PNG_")+size+"px_"+rgb+"_留白"+pad);
            string dest=stem;
            for(int j=2;Directory.Exists(dest)||File.Exists(dest);j++)dest=stem+"_"+j;
            Directory.CreateDirectory(dest);
            HashSet<string> used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> names=new List<string>();
            foreach(Item item in items) {
                string original=String.Concat(item.Name.Select(ch=>Path.GetInvalidFileNameChars().Contains(ch)?'_':ch)).TrimEnd(' ','.');
                if(original.Length==0) original="物品";
                string name=original;
                for(int j=2;!used.Add(name);j++) name=original+"_"+j;
                names.Add(Path.Combine(dest,name+".png"));
            }
            status("并行导出透明 PNG…");
            Parallel.For(0,items.Count,new ParallelOptions{MaxDegreeOfParallelism=6},i=>Split(items[i],pixels,4*maxW,gap,pad,names[i]));
            status("完成 "+items.Count+" 张");
            return dest;
        } finally {
            try { File.Delete(input); File.Delete(output); Directory.Delete(tmp,false); } catch(IOException){}
        }
    }

    [STAThread] static void Main(string[] args) {
        if(args.Length==2 && args[0]=="--test") {
            try {Console.WriteLine(Export(args[1],2,"000000",2,true,true,Console.WriteLine));}
            catch(Exception ex) {Console.Error.WriteLine(ex.GetBaseException());Environment.ExitCode=1;}
            return;
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Form f=new Form {AllowDrop=true,Text="物品快速导出  |  Photoshop",ClientSize=new Size(464,403),StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,Font=new Font("Microsoft YaHei UI",10),AutoScaleMode=AutoScaleMode.Dpi};
        var source=new TextBox{Left=22,Top=21,Width=316,ReadOnly=true,AllowDrop=true};
        var choose=new Button{Left=346,Top=19,Width=95,Height=32,Text="选择 PSD"};
        var skip=new CheckBox{Left=22,Top=59,Width=426,Height=26,Checked=true,Text="跳过铺满画布的完全不透明底层（背景）"};
        f.Controls.AddRange(new Control[]{source,choose,skip});
        f.Controls.Add(new Label{Left=22,Top=94,Width=433,Height=48,Text="读取已保存的 PSD，仅导出可见层。每层单独一张。\n按原始像素统一外描边，不保留原有的图层样式。"});
        f.Controls.Add(new Label{Left=22,Top=150,Width=124,Text="外描边（px）"});
        f.Controls.Add(new Label{Left=167,Top=150,Width=124,Text="描边颜色"});
        f.Controls.Add(new Label{Left=312,Top=150,Width=136,Text="透明留白（px）"});
        var size=new NumericUpDown{Left=22,Top=176,Width=123,Minimum=1,Maximum=64,Value=2};
        var color=new TextBox{Left=167,Top=176,Width=123,Text="#000000",MaxLength=7};
        var padding=new NumericUpDown{Left=312,Top=176,Width=128,Minimum=0,Maximum=128,Value=2};
        var trial=new Button{Left=22,Top=221,Width=192,Height=40,Text="试导出第一张"};
        var run=new Button{Left=226,Top=221,Width=214,Height=40,Text="导出全部",BackColor=Color.FromArgb(25,90,180),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
        var status=new Label{Left=22,Top=280,Width=422,Height=32,Text="请先保存 PSD，关闭 Photoshop 弹窗后开始。"};
        var folder=new LinkLabel{Left=22,Top=318,Width=420,Height=32,Text="打开输出文件夹",Visible=false};
        f.Controls.AddRange(new Control[]{size,color,padding,trial,run,status,folder});
        f.Controls.Add(new Label{Left=22,Top=361,Width=432,Height=32,ForeColor=Color.DimGray,Text="适用 sRGB 8 位、无分组、无蒙版、正常混合的物品层。"});
        string settings=Path.Combine(root,"options.txt"), request=Path.Combine(root,"current.txt");
        Action<string> selectFile=delegate(string val){
            source.Text=val;source.SelectionStart=source.Text.Length;source.ScrollToCaret();folder.Visible=false;
        };
        if(File.Exists(settings)){
            string[] v=File.ReadAllLines(settings);
            int a,b;
            if(v.Length>=5 && int.TryParse(v[1],out a) && int.TryParse(v[3],out b) && a>=1 && a<=64 && b>=0 && b<=128){
                if(File.Exists(v[0]))selectFile(v[0]);
                size.Value=a;color.Text=v[2];padding.Value=b;skip.Checked=(v[4]=="1");
            }
        }
        if(File.Exists(request)){
            string path=File.ReadAllText(request).TrimStart('\uFEFF').Trim();File.Delete(request);
            if(path.Length>0)selectFile(path);
        }
        if(args.Length==1 && File.Exists(args[0]))selectFile(Path.GetFullPath(args[0]));
        choose.Click+=delegate{using(OpenFileDialog picker=new OpenFileDialog{Filter="Photoshop 文档|*.psd",CheckFileExists=true}) {
            if(picker.ShowDialog(f)==DialogResult.OK)selectFile(picker.FileName);
        }};
        DragEventHandler drag=delegate(object o,DragEventArgs e){if(choose.Enabled && e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
        DragEventHandler drop=delegate(object o,DragEventArgs e){if(choose.Enabled && e.Data.GetDataPresent(DataFormats.FileDrop))selectFile(((string[])e.Data.GetData(DataFormats.FileDrop))[0]);};
        f.DragEnter+=drag;source.DragEnter+=drag;f.DragDrop+=drop;source.DragDrop+=drop;
        bool busy=false;
        string dest=null;
        folder.LinkClicked+=delegate{if(dest!=null && Directory.Exists(dest)) Process.Start("explorer.exe","\""+dest+"\"");};
        f.FormClosing+=delegate(object sender,FormClosingEventArgs ev){if(busy)ev.Cancel=true;};
        EventHandler handler=delegate(object sender,EventArgs ev) {
            if(busy)return;
            string rgb=color.Text.Trim().TrimStart('#').ToUpperInvariant();
            if(!Regex.IsMatch(rgb,@"\A[0-9A-F]{6}\z")) { MessageBox.Show(f,"请填写六位十六进制颜色，例如 #202020。");return; }
            int w=(int)size.Value,p=(int)padding.Value;
            bool first=sender==trial, ignore=skip.Checked;
            string file=source.Text;
            if(!File.Exists(file) || !file.EndsWith(".psd",StringComparison.OrdinalIgnoreCase)){MessageBox.Show(f,"请选择已保存的 PSD 文件。");return;}
            File.WriteAllLines(settings,new[]{file,w.ToString(),"#"+rgb,p.ToString(),ignore?"1":"0"});
            folder.Visible=false;
            busy=true;
            choose.Enabled=skip.Enabled=trial.Enabled=run.Enabled=size.Enabled=color.Enabled=padding.Enabled=false;
            Thread worker=new Thread(new ThreadStart(delegate {
                try {
                    dest=Export(file,w,rgb,p,first,ignore,delegate(string msg){f.BeginInvoke(new Action(delegate{status.Text=msg;}));});
                    f.BeginInvoke(new Action(delegate{folder.Text="打开 "+Path.GetFileName(dest); folder.Visible=true;}));
                } catch(Exception ex) {
                    Exception error=ex.GetBaseException();
                    string msg=error is COMException ? "Photoshop 暂时无法响应，请确认已启动且没有打开对话框。\n"+error.Message : error.Message;
                    f.BeginInvoke(new Action(delegate{ status.Text="导出未完成";MessageBox.Show(f,msg,"快速导出"); }));
                } finally {
                    f.BeginInvoke(new Action(delegate{busy=false;choose.Enabled=skip.Enabled=trial.Enabled=run.Enabled=size.Enabled=color.Enabled=padding.Enabled=true;}));
                }
            }));
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        };
        trial.Click+=handler;run.Click+=handler;
        f.Shown+=delegate{f.Activate();};
        Application.Run(f);
    }
}
