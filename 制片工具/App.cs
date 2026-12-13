using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

class Job
{
    public double ppi,lpi;
    public int width,height,levels;
    public bool radial;
    public string output;
    public int Count {get{return Math.Max(1,(int)Math.Floor(ppi/lpi+.5));}}
    public double W {get{return width*25.4/ppi;}}
    public double H {get{return height*25.4/ppi;}}
    public Job(string[] values,bool useBlades)
    {
        var style=NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingWhite|NumberStyles.AllowTrailingWhite;
        if (!double.TryParse(values[0],style,CultureInfo.InvariantCulture,out ppi)||
            !double.TryParse(values[1],style,CultureInfo.InvariantCulture,out lpi)||
            ppi<=0||lpi<=0||double.IsInfinity(ppi)||double.IsInfinity(lpi))
            throw new ArgumentException("PPI 和 LPI 需为正数，小数点用英文句点。");
        if (!int.TryParse(values[2],out width)||!int.TryParse(values[3],out height)||width<=0||height<=0)
            throw new ArgumentException("宽和高需填写正整数像素。");
        if (!int.TryParse(values[4],out levels)||levels<2||levels>256)
            throw new ArgumentException("灰度级数需为 2 到 256 之间的整数。");
        if (W>=500||H<=0||W<=0||double.IsInfinity(H))
            throw new ArgumentException("50 cm 环拍半径需大于六棱柱外接圆半径，请核对屏幕尺寸。");
        if (ppi/lpi>width||ppi/lpi<1)
            throw new ArgumentException("请确认每个柱镜至少覆盖 1 列，且屏宽可容纳 1 个完整节距。");
        radial=useBlades;
    }
    public static string Blender()
    {
        string local=@"D:\Blender 5.0\blender.exe";
        if (File.Exists(local)) return local;
        string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Blender Foundation");
        if (Directory.Exists(dir))
            foreach (string sub in Directory.GetDirectories(dir).OrderByDescending(s=>s))
                if (File.Exists(Path.Combine(sub,"blender.exe"))) return Path.Combine(sub,"blender.exe");
        foreach (string dirName in Environment.GetEnvironmentVariable("PATH").Split(';'))
            if (File.Exists(Path.Combine(dirName,"blender.exe"))) return Path.Combine(dirName,"blender.exe");
        return "";
    }
    static string Q(string path){return "\""+path+"\"";}
    public string Run(string scene,string app,string folder,Action<int,string> report)
    {
        if (!File.Exists(app)||!app.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请指定 Blender 的 blender.exe。");
        if (!File.Exists(scene)||!scene.EndsWith(".blend",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请选择已保存的 .blend 文件。");
        if (string.IsNullOrWhiteSpace(folder)) throw new ArgumentException("请选择输出目录。");
        string id=Guid.NewGuid().ToString("N");
        string name=string.Format("{0}_{1}PPI_{2}LPI_{3}_{4:yyyyMMdd_HHmmss}",Path.GetFileNameWithoutExtension(scene),ppi,lpi,radial?"径向":"普通",DateTime.Now);
        output=Path.GetFullPath(Path.Combine(folder,name));
        if (Directory.Exists(output)) output+="_"+id.Substring(0,6);
        Directory.CreateDirectory(output);
        string tmp=Path.Combine(output,"EInk-"+id);
        Directory.CreateDirectory(tmp);
        string script=Path.Combine(tmp,"plates.py"),json=Path.Combine(tmp,"job.json");
        string log=Path.Combine(output,"Blender.log");
        try
        {
            using (var src=Assembly.GetExecutingAssembly().GetManifestResourceStream("plates.py"))
            using (var dst=File.Create(script)) src.CopyTo(dst);
            File.WriteAllText(json,new JavaScriptSerializer().Serialize(this),new UTF8Encoding(false));
            var info=new ProcessStartInfo(app,"-b --factory-startup --disable-autoexec "+Q(Path.GetFullPath(scene))+
                " --python-exit-code 1 -P "+Q(script)+" -- "+Q(json));
            info.UseShellExecute=false;
            info.CreateNoWindow=true;
            info.RedirectStandardOutput=info.RedirectStandardError=true;
            info.StandardOutputEncoding=info.StandardErrorEncoding=Encoding.UTF8;
            using (var proc=new Process())
            using (var writer=new StreamWriter(log,false,Encoding.UTF8))
            {
                proc.StartInfo=info;
                writer.AutoFlush=true;
                DataReceivedEventHandler line=(sender,e)=>{
                    if (e.Data==null) return;
                    lock(writer) writer.WriteLine(e.Data);
                    if (!e.Data.StartsWith("PLATE ")) return;
                    string[] fields=e.Data.Split(new[]{' '},3);
                    int pct;
                    if (fields.Length!=3||!int.TryParse(fields[1],out pct)) return;
                    string message=fields[2];
                    if (message.StartsWith("Blender")) message=message.Replace("Blender","正在环拍").Replace(" deg","°");
                    else if (message=="Optics") message="计算各柱镜到像素列的折射光路";
                    else if (message=="OK") message="核对输出文件";
                    else message="求解并校验底片  "+message+" / H6";
                    report(pct,message);
                };
                proc.OutputDataReceived+=line;
                proc.ErrorDataReceived+=line;
                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                proc.WaitForExit();
                if (proc.ExitCode!=0||!File.Exists(Path.Combine(output,"参数.md"))||
                    Enumerable.Range(1,6).Any(i=>!File.Exists(Path.Combine(output,"H"+i+".png"))))
                    throw new Exception("Blender 未完成制片。请查看日志。\n"+log);
            }
            File.Delete(log);
            return output;
        }
        finally
        {
            if (Path.GetDirectoryName(tmp)==output&&Path.GetFileName(tmp)=="EInk-"+id)
            {
                foreach (string file in Directory.GetFiles(tmp)) File.Delete(file);
                Directory.Delete(tmp);
            }
        }
    }
}

class Plates:Form
{
    readonly TextBox[] fields=new TextBox[5];
    readonly string[] titles={"屏幕密度","光栅线数","屏幕宽度","屏幕高度","灰度级数"};
    readonly string[] units={"PPI","LPI","px","px","级"};
    readonly Bitmap dots=Paper.Asset("dots"),folderArt=Paper.Asset("folder"),gear=Paper.Asset("gear"),
        modelArt=Paper.Asset("model"),logo=Paper.Asset("logo");
    readonly ToolTip tips=new ToolTip();
    readonly float scale;
    TextBox scene,app,folder;
    CheckBox radial;
    Button start,open;
    string last,error,status;
    int progress;
    Job current;
    bool busy,failed;
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    int Px(int n){return (int)Math.Round(n*scale);}
    T Put<T>(T c,int x,int y,int w,int h) where T:Control
    {
        c.SetBounds(Px(x),Px(y),Px(w),Px(h));
        Controls.Add(c);
        return c;
    }
    TextBox Input(string name,string value,int x,int y,int w,bool number)
    {
        var box=new TextBox{Text=value,AccessibleName=name,BorderStyle=BorderStyle.None,
            BackColor=Color.White,ForeColor=Paper.Ink,Font=new Font(number?"Segoe UI":"Microsoft YaHei UI",
            (number?17:14)*scale,number?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel)};
        box.SetBounds(Px(x),Px(y)-box.PreferredHeight/2,Px(w),box.PreferredHeight);
        Controls.Add(box);
        box.GotFocus+=(s,e)=>Invalidate();
        box.LostFocus+=(s,e)=>Invalidate();
        return box;
    }
    TextBox PathBox(string title,string value,int y,string filter)
    {
        var box=Input(title,value,143,y,358,false);
        var browse=Put(new InkButton("浏览",scale),511,y-16,72,32);
        browse.AccessibleName="浏览"+title;
        tips.SetToolTip(box,value);
        box.TextChanged+=(s,e)=>{tips.SetToolTip(box,box.Text);Invalidate();};
        browse.Click+=(s,e)=>{
            if (filter==null)
            {
                using(var d=new FolderBrowserDialog())
                {
                    d.SelectedPath=box.Text;
                    if (d.ShowDialog()==DialogResult.OK) box.Text=d.SelectedPath;
                }
            }
            else using(var d=new OpenFileDialog())
            {
                d.Filter=filter;
                if (File.Exists(box.Text)) d.InitialDirectory=Path.GetDirectoryName(box.Text);
                if (d.ShowDialog()==DialogResult.OK) box.Text=d.FileName;
            }
            box.Select(box.TextLength,0);
            box.ScrollToCaret();
        };
        return box;
    }
    void UpdateInfo()
    {
        try
        {
            current=new Job(fields.Select(f=>f.Text).ToArray(),radial.Checked);
            error=null;
        }
        catch (ArgumentException ex)
        {
            current=null;
            error=ex.Message;
        }
        start.Enabled=!busy&&error==null;
        Invalidate();
    }
    void Section(Graphics g,int cy,Image art,string text,int end)
    {
        g.DrawImage(art,30,cy-16,32,32);
        g.Word(text,70,cy,17,Paper.Ink,true);
        using(var pen=new Pen(Paper.Border)) g.DrawLine(pen,end,cy,586,cy);
    }
    void Entry(Graphics g,TextBox box,int x,int y,int w)
    {
        g.Box(x,y-20,w,40,8,Color.White,box.Focused?Paper.Blue:Paper.Border,box.Focused?1.7f:1);
    }
    void Details(Graphics g)
    {
        var state=g.Save();
        using(var card=Paper.Round(617,24,310,506,18))
        using(var wash=new System.Drawing.Drawing2D.LinearGradientBrush(new Point(616,21),new Point(930,536),
            Color.FromArgb(220,241,255),Color.FromArgb(244,248,255)))
        using(var line=new Pen(Color.FromArgb(206,226,248)))
        {
            g.FillPath(wash,card);
            g.SetClip(card,System.Drawing.Drawing2D.CombineMode.Intersect);
            g.DrawImage(dots,710,24,217,168);
            g.Word("装置示意",639,52,15,Paper.Ink,true);
            Paper.Diagram(g,modelArt,String.Equals(scene.Text.Trim().Trim('"'),@"E:\Models\Tribbie\Tribbie.blend",StringComparison.OrdinalIgnoreCase));
            g.Box(630,297,284,220,13,Color.FromArgb(211,255,255,255),Color.Transparent);
            var names=new[]{"每面视图","每个柱镜","单屏尺寸","环拍半径"};
            string[] values=current==null?new[]{"—","—","—","500 mm"}:new[]{
                current.Count+" 帧",(current.ppi/current.lpi).ToString("0.####")+" 列",
                string.Format("{0:0.###} × {1:0.###} mm",current.W,current.H),"500 mm"};
            for (int i=0;i<4;i++)
            {
                int y=327+i*53;
                if (i>0) g.DrawLine(line,649,y-26,896,y-26);
                g.Word(names[i],649,y,14,Paper.Dim);
                g.Word(values[i],895,y,values[i].Length>20?12:i==0?20:14,i==0?Paper.Blue:Paper.Ink,true,StringAlignment.Far);
            }
            g.ResetClip();
            g.DrawPath(line,card);
        }
        g.Restore(state);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (start==null) return;
        var g=e.Graphics;
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.DrawImage(logo,26,23,56,56);
        g.Word("六面墨水屏制片",93,39,25,Paper.Ink,true);
        g.Word("E - I N K   S C R E E N",94,68,11,Paper.Blue,true);
        Section(g,114,folderArt,"文件设置",156);
        string[] labels={"模型文件","Blender","输出目录"};
        var boxes=new[]{scene,app,folder};
        for (int i=0;i<3;i++)
        {
            int y=161+i*52;
            g.Word(labels[i],33,y,14,Paper.Dim,true);
            Entry(g,boxes[i],130,y,456);
        }
        Section(g,326,gear,"屏幕与光栅",174);
        for (int i=0;i<5;i++)
        {
            int x=32+113*i;
            g.Word(titles[i],x,368,14,Paper.Dim);
            Entry(g,fields[i],x,409,102);
            g.Word(units[i],x+90,409,13,Paper.Dim,false,StringAlignment.Far);
        }
        Details(g);
        using(var line=new Pen(Paper.Border)) g.DrawLine(line,0,554,956,554);
        var signal=error!=null||failed?Color.FromArgb(204,68,53):busy?Paper.Blue:Color.FromArgb(10,158,120);
        using(var b=new SolidBrush(Color.FromArgb(38,signal))) g.FillEllipse(b,32,579,16,16);
        using(var b=new SolidBrush(signal)) g.FillEllipse(b,36,583,8,8);
        string head=error!=null?"请检查参数":busy?"制片中    "+progress+"%":failed?"制片未完成":last==null?"准备就绪":"制片完成";
        g.Word(head,57,587,15,Paper.Ink,true);
        g.Word(error??status,33,612,13,error==null?Paper.Dim:signal);
        if (busy)
        {
            g.Box(0,552,956,4,2,Paper.Pale,Color.Transparent);
            if (progress>0) g.Box(0,552,9.56f*progress,4,2,Paper.Blue,Color.Transparent);
        }
    }
    async void Generate(object sender,EventArgs e)
    {
        try
        {
            var job=current;
            string model=scene.Text.Trim().Trim('"'),exe=app.Text.Trim().Trim('"'),dest=folder.Text.Trim().Trim('"');
            busy=true;
            failed=false;
            foreach (Control c in Controls) c.Enabled=false;
            status="启动 Blender，首次渲染可能需要编译着色器…";
            progress=0;
            start.Text="正在生成";
            Invalidate();
            last=await Task.Run(()=>job.Run(model,exe,dest,(pct,message)=>{
                BeginInvoke((Action)(()=>{progress=pct;status=message;Invalidate();}));
            }));
            status="已生成并校验 H1–H6 六张底片和参数.md";
        }
        catch (Exception ex)
        {
            failed=true;
            status="请检查文件路径与 Blender 设置后重试";
            MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        finally
        {
            busy=false;
            foreach (Control c in Controls) c.Enabled=true;
            open.Enabled=last!=null;
            start.Text="生成六张底片";
            UpdateInfo();
        }
    }
    Plates(string model)
    {
        Text="六面墨水屏制片  ·  E-InkScreen";
        Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        DoubleBuffered=true;
        BackColor=Color.White;
        AutoScaleMode=AutoScaleMode.None;
        var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
        using(var g=Graphics.FromHwnd(IntPtr.Zero))
            scale=Math.Min(g.DpiX/96f,Math.Min((screen.Width-36)/956f,(screen.Height-70)/642f));
        ClientSize=new Size(Px(956),Px(642));
        FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=false;
        StartPosition=FormStartPosition.CenterScreen;
        scene=PathBox("模型文件",model,161,"Blender 场景|*.blend");
        app=PathBox("Blender 程序",Job.Blender(),213,"Blender|blender.exe");
        folder=PathBox("输出目录",Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location),"制片输出"),265,null);
        string[] defaults={"300","50","945","1512","16"};
        for (int i=0;i<5;i++)
        {
            fields[i]=Input(titles[i]+units[i],defaults[i],44+113*i,409,60,true);
            fields[i].TextChanged+=(s,e)=>UpdateInfo();
        }
        radial=Put(new ModeSwitch(scale),32,462,554,67);
        radial.CheckedChanged+=(s,e)=>UpdateInfo();
        status="输出 6 张灰度 PNG 和 1 份参数表";
        open=Put(new InkButton("打开输出目录",scale),566,575,152,46);
        open.Enabled=false;
        open.Click+=(s,e)=>{if (Directory.Exists(last)) Process.Start("explorer.exe","\""+last+"\"");};
        start=Put(new InkButton("生成六张底片",scale,true),731,575,196,46);
        start.Click+=Generate;
        ActiveControl=start;
        FormClosing+=(s,e)=>{if (busy) e.Cancel=true;};
        UpdateInfo();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach(var img in new[]{dots,folderArt,gear,modelArt,logo}) img.Dispose();
            tips.Dispose();
        }
        base.Dispose(disposing);
    }
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length>=1&&args[0]=="--run")
        {
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
            Console.SetError(new StreamWriter(Console.OpenStandardError(),new UTF8Encoding(false)){AutoFlush=true});
            try
            {
                if (args.Length!=9&&args.Length!=10) throw new ArgumentException("--run model.blend ppi lpi width height levels radial|plain folder [blender.exe]");
                if (args[7]!="plain"&&args[7]!="radial") throw new ArgumentException("radial / plain");
                var job=new Job(args.Skip(2).Take(5).ToArray(),args[7]=="radial");
                Console.WriteLine(job.Run(args[1],args.Length==10?args[9]:Job.Blender(),args[8],(p,m)=>Console.WriteLine(p+"% "+m)));
                return 0;
            }
            catch (Exception ex){Console.Error.WriteLine(ex.Message);return 1;}
        }
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string model=args.Length>0?args[0]:@"E:\Models\Tribbie\Tribbie.blend";
        Application.Run(new Plates(File.Exists(model)?model:""));
        return 0;
    }
}
