using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;

static class Paper
{
    public static readonly Color Ink=Color.FromArgb(21,42,74),Dim=Color.FromArgb(80,101,132),
        Blue=Color.FromArgb(22,100,231),Border=Color.FromArgb(213,225,240);
    public static readonly Color Pale=Color.FromArgb(244,249,255);
    public static Bitmap Asset(string name)
    {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(var image=Image.FromStream(stream)) return new Bitmap(image);
    }
    public static GraphicsPath Round(float x,float y,float w,float h,float r)
    {
        var p=new GraphicsPath();
        float d=2*r;
        p.AddArc(x,y,d,d,180,90);
        p.AddArc(x+w-d,y,d,d,270,90);
        p.AddArc(x+w-d,y+h-d,d,d,0,90);
        p.AddArc(x,y+h-d,d,d,90,90);
        p.CloseFigure();
        return p;
    }
    public static void Box(this Graphics g,float x,float y,float w,float h,float r,Color fill,Color edge,float stroke=1)
    {
        using(var path=Round(x,y,w,h,r))
        using(var b=new SolidBrush(fill))
        using(var p=new Pen(edge,stroke))
        {
            g.FillPath(b,path);
            if (edge.A!=0) g.DrawPath(p,path);
        }
    }
    public static void Word(this Graphics g,string text,float x,float cy,float size,Color color,bool bold=false,StringAlignment align=StringAlignment.Near)
    {
        using(var font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var format=new StringFormat(StringFormat.GenericTypographic))
        using(var brush=new SolidBrush(color))
        {
            format.Alignment=align;
            format.LineAlignment=StringAlignment.Center;
            g.DrawString(text,font,brush,new PointF(x,cy),format);
        }
    }
    public static void Folder(this Graphics g,float x,float y,Color color)
    {
        using(var p=new Pen(color,1.55f))
        {
            p.LineJoin=LineJoin.Round;
            g.DrawPolygon(p,new[]{new PointF(x,y),new PointF(x+6,y),new PointF(x+8.5f,y+2.6f),
                new PointF(x+17,y+2.6f),new PointF(x+17,y+13),new PointF(x,y+13)});
            g.DrawLine(p,x,y+5.5f,x+17,y+5.5f);
        }
    }

    public static void Diagram(Graphics g,Bitmap example,bool isTribbie)
    {
        // 以正面为中心绘制柱镜与环拍轨道。此处展示装置结构，未调用光学求解。
        var state=g.Save();
        g.TranslateTransform(773,181);
        using(var line=new Pen(Color.FromArgb(132,190,241),1.25f))
        {
            line.DashPattern=new float[]{4,4};
            g.DrawArc(line,-130,-20,260,72,178,184);
        }
        using(var shadow=new SolidBrush(Color.FromArgb(12,33,117,226)))
            for (int i=0;i<8;i++) g.FillEllipse(shadow,-66-i*4,79-i,132+i*8,16+i*2);
        var top=new[]{new Point(-48,-101),new Point(48,-101),new Point(91,-84),new Point(47,-68),new Point(-47,-68),new Point(-91,-84)};
        var left=new[]{top[5],top[4],new Point(-47,87),new Point(-91,66)};
        var right=new[]{top[3],top[2],new Point(91,66),new Point(47,87)};
        using(var edge=new Pen(Color.FromArgb(66,145,225),1.25f))
        using(var cap=new LinearGradientBrush(new Point(0,-102),new Point(0,-67),Color.White,Color.FromArgb(181,221,255)))
        using(var a=new LinearGradientBrush(new Point(-92,0),new Point(-46,0),Color.FromArgb(79,170,241),Color.FromArgb(202,237,255)))
        using(var b=new LinearGradientBrush(new Point(46,0),new Point(92,0),Color.FromArgb(75,161,253),Color.FromArgb(39,102,218)))
        {
            g.FillPolygon(cap,top);
            g.FillPolygon(a,left);
            g.FillPolygon(b,right);
            using(var stripe=new Pen(Color.FromArgb(72,255,255,255),.8f))
                for (int x=50;x<91;x+=3)
                {
                    float k=(x-47)/44f;
                    g.DrawLine(stripe,x,-68-16*k,x,87-21*k);
                    g.DrawLine(stripe,-x,-68-16*k,-x,87-21*k);
                }
            g.FillRectangle(Brushes.White,-47,-68,94,155);
            if (isTribbie)
            {
                var gray=new ColorMatrix(new[]{
                    new float[]{.299f,.299f,.299f,0,0},new float[]{.587f,.587f,.587f,0,0},
                    new float[]{.114f,.114f,.114f,0,0},new float[]{0,0,0,1,0},new float[]{0,0,0,0,1}});
                using(var attr=new ImageAttributes())
                {
                    attr.SetColorMatrix(gray);
                    g.DrawImage(example,new Rectangle(-44,-61,88,141),0,0,example.Width,example.Height,GraphicsUnit.Pixel,attr);
                }
            }
            else
            {
                using(var grid=new Pen(Color.FromArgb(223,236,252)))
                    for(int x=-40;x<=40;x+=10) g.DrawLine(grid,x,-67,x,86);
                g.Word("H1",0,8,25,Blue,true,StringAlignment.Center);
            }
            g.DrawPolygon(edge,top);
            g.DrawPolygon(edge,left);
            g.DrawPolygon(edge,right);
            g.DrawLine(edge,-47,87,47,87);
        }
        using(var track=new Pen(Color.FromArgb(0,161,235),1.6f))
        {
            g.DrawArc(track,-130,-20,260,72,-4,188);
            g.DrawLine(track,63,47,54,43);
            g.DrawLine(track,63,47,55,52);
        }
        g.FillEllipse(Brushes.White,-126,24,13,13);
        g.FillEllipse(Brushes.DeepSkyBlue,-123,27,7,7);
        g.Restore(state);
    }
}

class InkButton:Button
{
    readonly float scale;
    readonly bool primary,browse;
    bool hot;
    public InkButton(string text,float zoom,bool main=false)
    {
        Text=text;
        scale=zoom;
        primary=main;
        browse=text=="浏览";
        Cursor=Cursors.Hand;
        BackColor=Color.White;
        FlatStyle=FlatStyle.Flat;
        FlatAppearance.BorderSize=0;
        DoubleBuffered=true;
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.Clear(BackColor);
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float w=Width/scale,h=Height/scale,cy=h/2;
        bool active=Enabled&&(hot||Focused);
        Color fg=Enabled?Paper.Blue:Color.FromArgb(139,158,183);
        if (primary&&Enabled)
        {
            using(var path=Paper.Round(1,1,w-2,h-2,10))
            using(var blue=new LinearGradientBrush(new Point(0,0),new Point((int)w,0),
                active?Color.FromArgb(0,114,243):Color.FromArgb(0,146,247),
                active?Color.FromArgb(22,62,209):Color.FromArgb(42,89,245)))
                g.FillPath(blue,path);
            fg=Color.White;
        }
        else g.Box(1,1,w-2,h-2,browse?6:10,active?Color.FromArgb(231,243,255):Enabled?Color.White:Paper.Pale,
            browse?Color.Transparent:active?fg:Paper.Border);
        if (browse)
        {
            g.Folder(9,cy-6.5f,fg);
            g.Word("浏览",33,cy,13,fg,true);
        }
        else if (primary)
        {
            g.Word(Text,w/2-12,cy,16,fg,true,StringAlignment.Center);
            using(var p=new Pen(fg,1.8f))
            {
                g.DrawLine(p,w-47,cy,w-32,cy);
                g.DrawLines(p,new[]{new PointF(w-38,cy-6),new PointF(w-32,cy),new PointF(w-38,cy+6)});
            }
        }
        else
        {
            g.Folder(18,cy-6.5f,fg);
            g.Word(Text,45,cy,14,fg,true);
        }
        if (Focused&&ShowFocusCues) ControlPaint.DrawFocusRectangle(g,new Rectangle(5,5,(int)w-10,(int)h-10));
    }
}

class ModeSwitch:CheckBox
{
    readonly float scale;
    public ModeSwitch(float zoom)
    {
        scale=zoom;
        Cursor=Cursors.Hand;
        Text="径向隔片补偿";
        DoubleBuffered=true;
        BackColor=Color.White;
        Checked=true;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.Clear(BackColor);
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        var color=Enabled?(Checked?Paper.Blue:Paper.Dim):Color.Gray;
        g.Box(1,1,552,65,11,Checked?Paper.Pale:Color.FromArgb(248,250,252),
            Focused?Paper.Blue:Checked?Color.FromArgb(206,227,251):Paper.Border);
        g.Word(Text,17,21,15,Paper.Ink,true);
        g.Word(Checked?"适用于装有径向隔片的光栅。仅贴普通柱镜膜时请关闭。":"使用普通柱镜膜，按无隔片光路计算底片。",17,46,13,Paper.Dim);
        g.Box(491,21,45,25,12.5f,Checked?color:Color.FromArgb(159,176,196),Color.Transparent);
        g.FillEllipse(Brushes.White,Checked?514:494,24,19,19);
    }
}
