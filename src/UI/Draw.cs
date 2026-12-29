using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Linq;

internal sealed class Hit {
    internal string Id;
    internal Rectangle Bounds;
    internal Hit(string id,Rectangle bounds){Id=id;Bounds=bounds;}
}
internal sealed partial class View : IDisposable {
    internal const int W=748,H=536;
    const int Left=30,Right=W-30,Wide=W-60;
    readonly Dictionary<string,Bitmap> art=new Dictionary<string,Bitmap>();
    readonly Dictionary<int,Font> fonts=new Dictionary<int,Font>();
    readonly List<Hit> hits=new List<Hit>();
    internal IList<Hit> Hits {get{return hits;}}
    internal Rectangle Field;
    Graphics g;Hub s;string hot,focus,pressed;
    internal static Color C(int rgb){return Color.FromArgb(255,rgb>>16,rgb>>8&255,rgb&255);}
    const int White=0xeee9de,Gold=0xffd77f,Ink=0x15181c,Soft=0xb1b4b8,Dim=0x9b9ea3,
        Edge=0x3a3e40,Green=0x9ed78f,Warm=0xd7c196,Red=0xf09c89;
    internal View(){
        foreach(string key in new[]{"brand","close","left","right","center"}){
            using(Stream src=Assembly.GetExecutingAssembly().GetManifestResourceStream(key))
            using(Bitmap b=new Bitmap(src))art.Add(key,new Bitmap(b));
        }
    }
    public void Dispose(){foreach(var b in art.Values)b.Dispose();foreach(var f in fonts.Values)f.Dispose();}
    internal string At(Point p){for(int i=hits.Count-1;i>=0;--i)if(hits[i].Bounds.Contains(p))return hits[i].Id;return "";}
    Font Face(int size,bool bold){
        Font f; int key=bold?size+100:size;
        if(!fonts.TryGetValue(key,out f))fonts[key]=f=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        return f;
    }
    partial void CheckText(string text,int w,Font face,StringFormat fmt);
    void T(string text,int x,int y,int w,int h,int size,int color,bool bold=false,int align=0){
        if(String.IsNullOrEmpty(text))return;
        using(var fmt=new StringFormat(StringFormatFlags.NoWrap)){
            fmt.LineAlignment=StringAlignment.Center;
            fmt.Alignment=(StringAlignment)align;fmt.Trimming=StringTrimming.EllipsisCharacter;
            CheckText(text,w,Face(size,bold),fmt);
            using(var brush=new SolidBrush(C(color)))g.DrawString(text,Face(size,bold),brush,new RectangleF(x,y,w,h),fmt);
        }
    }
    static GraphicsPath Round(int x,int y,int w,int h,int r){
        var p=new GraphicsPath();float a=2*r;
        p.AddArc(x,y,a,a,180,90);p.AddArc(x+w-a,y,a,a,270,90);p.AddArc(x+w-a,y+h-a,a,a,0,90);
        p.AddArc(x,y+h-a,a,a,90,90);p.CloseFigure();return p;
    }
    void Box(int x,int y,int w,int h,int r,int color,int stroke=-1,int bottom=-1){
        using(var path=Round(x,y,w,h,r)){
            if(bottom>=0){using(var b=new LinearGradientBrush(new Rectangle(x,y,w,h),C(color),C(bottom),90f))g.FillPath(b,path);}
            else if(color>=0)using(var b=new SolidBrush(C(color)))g.FillPath(b,path);
            if(stroke>=0)using(var p=new Pen(C(stroke)))g.DrawPath(p,path);
        }
    }
    void Fill(int x,int y,int w,int h,int color){using(var b=new SolidBrush(C(color)))g.FillRectangle(b,x,y,w,h);}
    void Stroke(int x,int y,int x2,int y2,int c,float width=1){
        using(var p=new Pen(C(c),width){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(p,x,y,x2,y2);
    }
    void Disk(int x,int y,int radius,int color,bool fill=false,float width=1){
        if(fill)using(var b=new SolidBrush(C(color)))g.FillEllipse(b,x-radius,y-radius,radius*2,radius*2);
        else using(var p=new Pen(C(color),width))g.DrawEllipse(p,x-radius,y-radius,radius*2,radius*2);
    }
    void Icon(string name,int x,int y,int c){
        switch(name){
            case "down":Stroke(x-4,y-2,x,y+2,c,1.6f);Stroke(x,y+2,x+4,y-2,c,1.6f);break;
            case "right":Stroke(x-2,y-4,x+2,y,c,1.4f);Stroke(x+2,y,x-2,y+4,c,1.4f);break;
            case "left":Stroke(x+2,y-4,x-2,y,c,1.4f);Stroke(x-2,y,x+2,y+4,c,1.4f);break;
            case "lock":
                using(var p=new Pen(C(c),1.35f))g.DrawArc(p,x-4,y-7,8,10,180,180);
                Box(x-6,y-2,12,9,2,-1,c);Stroke(x,y+1,x,y+3,c,1.5f);break;
            case "pen":Stroke(x-4,y+3,x+4,y-5,c,3);Stroke(x-6,y+5,x-5,y+4,c,1.7f);Stroke(x+5,y-6,x+6,y-5,c,2);break;
            case "search":Disk(x-1,y-1,5,c,false,1.4f);Stroke(x+3,y+3,x+6,y+6,c,1.5f);break;
            case "add":Stroke(x-5,y,x+5,y,c,1.6f);Stroke(x,y-5,x,y+5,c,1.6f);break;
            case "tick":Stroke(x-4,y,x-1,y+3,c,1.7f);Stroke(x-1,y+3,x+5,y-3,c,1.7f);break;
            case "check":Disk(x,y,10,c,false,1.5f);Icon("tick",x,y,c);break;
            case "warn":Disk(x,y,10,c,false,1.5f);Stroke(x,y-5,x,y+1,c,1.6f);Disk(x,y+5,1,c,true);break;
            case "cross":Stroke(x-4,y-4,x+4,y+4,c,1.5f);Stroke(x-4,y+4,x+4,y-4,c,1.5f);break;
            case "cal":Disk(x,y,6,c,false,1.25f);Disk(x,y,1,c,true);for(int d=-1;d<=1;d+=2){Stroke(x+4*d,y,x+9*d,y,c);Stroke(x,y+d*4,x,y+d*9,c);}break;
        }
    }
    void Pic(string key,int x,int y,int w,int h){
        var b=art[key];
        using(var ia=new System.Drawing.Imaging.ImageAttributes()){
            ia.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(b,new Rectangle(x,y,w,h),0,0,b.Width,b.Height,GraphicsUnit.Pixel,ia);
        }
    }
    bool HitBox(string id,int x,int y,int w,int h){
        if(id.Length==0)return false;
        hits.Add(new Hit(id,new Rectangle(x,y,w,h)));
        return id==hot || id==focus;
    }
    void Ghost(string id,string text,int x,int y,int w,int h,int color=Warm,int size=14){
        bool hi=HitBox(id,x,y,w,h);T(text,x,y,w,h,size,hi?Gold:color,false,1);
    }
    void Button(string id,string text,int x,int y,int w,int h=35,bool add=false){
        bool hi=HitBox(id,x,y,w,h);if(pressed==id)y++;
        Box(x,y,w,h,4,hi?0x45433d:0x34383c,hi?0xb19a6f:0x585b5c,hi?0x342f28:0x25292d);
        if(add)Icon("add",x+18,y+h/2,hi?Gold:White);
        T(text,x+(add?14:0),y,w-(add?14:0),h,14,hi?Gold:White,false,1);
    }
    void Primary(string id,string text,int x=546,int y=425,int w=172,int h=46){
        bool hi=HitBox(id,x,y,w,h);if(pressed==id)y++;
        int height=h+8,l=height*114/128,r=height*292/128;
        int full=w+8;
        if(l+r>full)r=full-l;
        if(l+r<full)Pic("center",x-4+l-1,y-4,full-r-l+2,height);
        Pic("left",x-4,y-4,l,height);Pic("right",x-4+full-r,y-4,r,height);
        if(hi)using(var b=new SolidBrush(Color.FromArgb(45,247,160,39)))g.FillRectangle(b,x+6,y+4,w-12,h-8);
        T(text,x+1,y+1,w,h,h<44?15:17,0x300d03,true,1);
        T(text,x,y-1,w,h,h<44?15:17,hi?0xffefad:Gold,true,1);
    }
    void Choice(string id,string text,int x,int y,int w){
        bool hi=HitBox(id,x,y,w,34);Box(x,y,w,34,4,0x121518,hi?0xb79b69:0x4b4d4f);
        T(text,x+10,y,w-33,34,14,hi?Gold:White);Icon("down",x+w-16,y+18,Warm);
    }
    void Toggle(string id,bool on,int x,int y,int extraLeft=0){
        bool hi=HitBox(id,x-10-extraLeft,y-10,59+extraLeft,41);
        Box(x,y,39,21,10,on?0x684b25:0x15181a,hi?Gold:on?0xc7a363:0x666866);
        Disk(x+(on?28:11),y+10,7,on?Gold:0x999da1,true);
    }
    internal void Draw(Graphics graphics,Hub model,string over="",string key="",string down="",bool nativeField=false){
        s=model;g=graphics;hot=over;focus=key;pressed=down;hits.Clear();Field=Rectangle.Empty;
        g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
        g.Clear(C(0x0c0e10));
        Box(1,1,W-3,H-3,6,0x202327,0x837456,0x191c20);
        Box(3,3,W-7,H-7,5,-1,0x464440);
        Fill(5,5,W-10,68,0x191c20);Fill(5,73,W-10,1,0x4e473a);
        Pic("brand",12,3,68,68);T("无限",76,10,90,32,21,0xefdbb6,true);T("OctoCN 5.7.0",76,37,118,23,12,0xb4ac9e);
        for(int i=0;i<Hub.Titles.Length;i++){
            int x=182+i*109;
            bool hi=HitBox("tab:"+i,x,7,104,66),on=s.Page==i;
            T(Hub.Titles[i],x,6,104,66,16,on || hi?Gold:0xc2c3c5,on,1);
            if(on){
                for(int n=0;n<40;n++){
                    int lum=39+Math.Min(132,n*7);
                    int color=(lum+48)*65536+lum*256+(lum*2/3);
                    Fill(x+12+n,72,1,2,color);Fill(x+91-n,72,1,2,color);
                }
                using(var b=new SolidBrush(C(Gold)))g.FillPolygon(b,new[]{new Point(x+52,69),new Point(x+56,73),new Point(x+52,77),new Point(x+48,73)});
            }
        }
        if(HitBox("min",652,14,36,46))Box(654,21,32,32,3,Edge);
        Stroke(663,38,677,38,Soft,1.6f);
        if(HitBox("close",693,14,40,46))Box(695,19,36,36,4,0x604531);
        Pic("close",700,24,26,27);
        if(!s.HasHelp){Fill(5,405,W-10,1,0x464338);Fill(5,406,W-10,84,0x15181b);}
        if(s.Page==0)Play(nativeField);else if(s.Page==1)Patch();else if(s.Page==2)Preferences();else Instructions();
        Fill(5,490,W-10,1,0x323538);Fill(5,491,W-10,40,0x101316);
        Footer();
        if(s.Popup!=""){
            hits.Clear();Field=Rectangle.Empty;
            using(var b=new SolidBrush(Color.FromArgb(171,4,6,9)))g.FillRectangle(b,4,4,W-8,H-8);
            Overlay(nativeField);
        }
        if(s.Notice!=""){
            int width=Math.Min(590,Math.Max(155,36+s.Notice.Length*14)),x=(W-width)/2,y=s.Popup==""?84:26;
            Box(x,y,width,37,5,0x2f2b24,0x8f7850);T(s.Notice,x+6,y,width-12,37,14,Gold,false,1);
        }
        var chosen=hits.Find(a=>a.Id==focus);
        if(chosen!=null && focus!="search" && focus!="alias"){
            var r=Rectangle.Inflate(chosen.Bounds,-2,-2);
            using(var pen=new Pen(C(Gold),1){DashStyle=DashStyle.Dot})g.DrawRectangle(pen,r);
        }
    }
}
