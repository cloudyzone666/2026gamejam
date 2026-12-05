param(
    [string]$Source = '',
    [string]$ReferenceRoot = 'C:\Users\21712\Desktop'
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$bookReferences = @([System.Drawing.Bitmap].Assembly.Location, [System.Drawing.Color].Assembly.Location)
if (Test-Path (Join-Path $PSHOME 'System.Private.Windows.GdiPlus.dll')) {
    $bookReferences += (Join-Path $PSHOME 'System.Private.Windows.GdiPlus.dll')
    $bookReferences += (Join-Path $PSHOME 'System.Private.Windows.Core.dll')
}
Add-Type -ReferencedAssemblies $bookReferences -TypeDefinition @'
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
public static class BookUiPolish
{
    static int Clamp(double v) { return Math.Max(0,Math.Min(255,(int)Math.Round(v))); }
    static Color Mix(Color a,Color b,double t) { return Color.FromArgb(Clamp(a.A+(b.A-a.A)*t),Clamp(a.R+(b.R-a.R)*t),Clamp(a.G+(b.G-a.G)*t),Clamp(a.B+(b.B-a.B)*t)); }
    static double Noise(int x,int y) { unchecked { int n=x*374761393+y*668265263; n=(n^(n>>13))*1274126177; return ((n^(n>>16))&1023)/1023.0-0.5; } }
    static double SoftNoise(double x,double y,int seed) {
        int ix=(int)Math.Floor(x),iy=(int)Math.Floor(y);double u=x-ix,v=y-iy;u=u*u*(3-2*u);v=v*v*(3-2*v);
        double a=Noise(ix+seed,iy),b=Noise(ix+seed+1,iy),c=Noise(ix+seed,iy+1),d=Noise(ix+seed+1,iy+1);
        return (a+(b-a)*u)*(1-v)+(c+(d-c)*u)*v;
    }
    static void ExteriorUnmatte(Bitmap b) {
        // Recover foreground colour/coverage from white-matted edge pixels. Only pixels next to the outer transparent domain participate.
        using(var original=(Bitmap)b.Clone())for(int y=302;y<Math.Min(713,b.Height-4);y++)for(int x=4;x<b.Width-4;x++) {
            Color c=original.GetPixel(x,y);if(c.A==0)continue;bool exterior=false;
            for(int dy=-2;dy<=2&&!exterior;dy++)for(int dx=-2;dx<=2;dx++)if(original.GetPixel(x+dx,y+dy).A==0){exterior=true;break;}
            if(!exterior)continue;
            double r=255-c.R,g=255-c.G,blue=255-c.B,norm=r*r+g*g+blue*blue;if(norm<1)continue;
            Color best=c;double bestNorm=norm;
            for(int dy=-4;dy<=4;dy++)for(int dx=-4;dx<=4;dx++) {
                Color n=original.GetPixel(x+dx,y+dy);if(n.A<240)continue;
                double nr=255-n.R,ng=255-n.G,nb=255-n.B,nn=nr*nr+ng*ng+nb*nb;if(nn<=bestNorm*1.08)continue;
                double cosine=(r*nr+g*ng+blue*nb)/Math.Sqrt(norm*nn);
                if(cosine>0.993){best=n;bestNorm=nn;}
            }
            if(bestNorm>norm*1.18) {
                double coverage=(r*(255-best.R)+g*(255-best.G)+blue*(255-best.B))/bestNorm;
                b.SetPixel(x,y,Color.FromArgb(Clamp(c.A*Math.Min(1,coverage)),best.R,best.G,best.B));
            }
        }
    }
    static void ExteriorWhite(Bitmap b) {
        int w=b.Width,h=b.Height;var seen=new bool[w*h];var queue=new int[w*h];int head=0,tail=0;
        Action<int,int> visit=(x,y)=>{if(x<0||y<0||x>=w||y>=h)return;int n=y*w+x;if(seen[n])return;Color c=b.GetPixel(x,y);int low=Math.Min(c.R,Math.Min(c.G,c.B)),high=Math.Max(c.R,Math.Max(c.G,c.B));if(c.A>0&&(low<210||high-low>65))return;seen[n]=true;queue[tail++]=n;};
        for(int x=0;x<w;x++){visit(x,0);visit(x,h-1);}for(int y=0;y<h;y++){visit(0,y);visit(w-1,y);}
        while(head<tail){int n=queue[head++],x=n%w,y=n/w;b.SetPixel(x,y,Color.FromArgb(0,0,0,0));visit(x-1,y);visit(x+1,y);visit(x,y-1);visit(x,y+1);}
    }
    static Color Paper(int x,int y,bool right) {
        // The unpainted original page is RGB 220/215/188. Keep that colour around
        // the operation cutouts instead of introducing a brighter rectangular panel.
        double grain=Noise(x,y)*0.7;
        double light=right ? Math.Sin((x-640)/470.0*Math.PI)*0.6 : 0;
        return Color.FromArgb(255,Clamp(220+light+grain),Clamp(215+light+grain),Clamp(188+light+grain));
    }
    static GraphicsPath BookOutline() {
        var p=new GraphicsPath();
        p.StartFigure();p.AddBezier(199,320,211,303,268,306,311,310);
        p.AddBezier(311,310,396,309,450,318,506,319);
        p.AddBezier(506,319,535,320,553,325,583,343);
        p.AddBezier(583,343,600,354,609,353,630,344);
        p.AddBezier(630,344,747,332,889,317,1013,337);
        p.AddBezier(1013,337,1067,341,1096,358,1123,374);
        p.AddLine(1123,374,1182,660);
        p.AddBezier(1182,660,1185,668,1182,677,1177,685);
        p.AddBezier(1177,685,1174,691,1171,694,1164,695);
        p.AddBezier(1164,695,1009,702,798,699,681,705);
        p.AddBezier(681,705,618,709,582,704,558,707);
        p.AddLine(558,707,529,701);p.AddLine(529,701,517,703);p.AddLine(517,703,511,686);
        p.AddBezier(511,686,365,687,198,695,102,697);
        p.AddLine(102,697,74,696);
        p.AddBezier(74,696,66,696,61,692,57,685);
        p.AddLine(57,685,50,670);
        p.AddBezier(50,670,46,664,47,658,50,651);
        p.AddLine(50,651,178,339);p.AddLine(178,339,194,337);
        p.AddLine(194,337,199,320);p.CloseFigure();return p;
    }
    static GraphicsPath RightPage() {
        var p=new GraphicsPath();p.StartFigure();
        p.AddBezier(654,347,767,333,926,322,1044,341);
        p.AddBezier(1044,341,1066,345,1085,357,1091,380);
        p.AddLine(1091,380,1110,601);
        p.AddBezier(1110,601,971,591,758,610,623,641);
        p.AddBezier(623,641,646,548,646,433,654,347);p.CloseFigure();return p;
    }
    static double PolygonDistance(PointF[] q,double x,double y) {
        double d=100000;
        for(int i=0;i<q.Length;i++) {var a=q[i];var b=q[(i+1)%q.Length];double vx=b.X-a.X,vy=b.Y-a.Y,t=Math.Max(0,Math.Min(1,((x-a.X)*vx+(y-a.Y)*vy)/(vx*vx+vy*vy)));double dx=x-a.X-t*vx,dy=y-a.Y-t*vy;d=Math.Min(d,Math.Sqrt(dx*dx+dy*dy));}
        return d;
    }
    static void RemovePlus(Bitmap b,int cx,int cy) {
        int left=cx-26,top=cy-24,w=55,h=51;var mask=new bool[w*h];var colors=new Color[w*h];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++) {Color c=b.GetPixel(left+x,top+y);colors[y*w+x]=c;if(c.R>143&&c.G>119&&c.R-c.B>45&&Math.Abs(x-26)<24&&Math.Abs(y-24)<21)mask[y*w+x]=true;}
        var expanded=(bool[])mask.Clone();
        for(int y=1;y<h-1;y++)for(int x=1;x<w-1;x++)if(mask[y*w+x])for(int dy=-2;dy<=2;dy++)for(int dx=-2;dx<=2;dx++)if(y+dy>=0&&y+dy<h&&x+dx>=0&&x+dx<w)expanded[(y+dy)*w+x+dx]=true;
        mask=expanded;
        var rr=new double[w*h];var gg=new double[w*h];var bb=new double[w*h];
        for(int i=0;i<w*h;i++){rr[i]=mask[i]?123:colors[i].R;gg[i]=mask[i]?107:colors[i].G;bb[i]=mask[i]?86:colors[i].B;}
        for(int iteration=0;iteration<320;iteration++)for(int y=1;y<h-1;y++)for(int x=1;x<w-1;x++)if(mask[y*w+x]) {int i=y*w+x;rr[i]=(rr[i-1]+rr[i+1]+rr[i-w]+rr[i+w])/4;gg[i]=(gg[i-1]+gg[i+1]+gg[i-w]+gg[i+w])/4;bb[i]=(bb[i-1]+bb[i+1]+bb[i-w]+bb[i+w])/4;}
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(mask[y*w+x]){int i=y*w+x;b.SetPixel(left+x,top+y,Color.FromArgb(255,Clamp(rr[i]),Clamp(gg[i]),Clamp(bb[i])));}
    }
    static Bitmap Inpaint(Bitmap source,bool[] mask,int iterations) {
        int w=source.Width,h=source.Height;var colors=new Color[w*h];
        var rr=new double[w*h];var gg=new double[w*h];var bb=new double[w*h];
        double ar=0,ag=0,ab=0,count=0;
        for(int y=1;y<h-1;y++)for(int x=1;x<w-1;x++) {int i=y*w+x;Color c=source.GetPixel(x,y);colors[i]=c;
            if(!mask[i]&&(mask[i-1]||mask[i+1]||mask[i-w]||mask[i+w])){ar+=c.R;ag+=c.G;ab+=c.B;count++;}
        }
        count=Math.Max(1,count);
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){int i=y*w+x;Color c=source.GetPixel(x,y);colors[i]=c;rr[i]=mask[i]?ar/count:c.R;gg[i]=mask[i]?ag/count:c.G;bb[i]=mask[i]?ab/count:c.B;}
        for(int iteration=0;iteration<iterations;iteration++)for(int y=1;y<h-1;y++)for(int x=1;x<w-1;x++)if(mask[y*w+x]){int i=y*w+x;rr[i]=(rr[i-1]+rr[i+1]+rr[i-w]+rr[i+w])/4;gg[i]=(gg[i-1]+gg[i+1]+gg[i-w]+gg[i+w])/4;bb[i]=(bb[i-1]+bb[i+1]+bb[i-w]+bb[i+w])/4;}
        var result=(Bitmap)source.Clone();
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(mask[y*w+x]){int i=y*w+x;result.SetPixel(x,y,Color.FromArgb(colors[i].A,Clamp(rr[i]),Clamp(gg[i]),Clamp(bb[i])));}
        return result;
    }
    static void RemoveOldActionFaces(Bitmap b) {
        // The artist's brown backing is an irregular painted shape shared by the
        // four old green faces. Only green pigment and its thin dark perimeter
        // are repaired; all surrounding ochre strokes keep their original pixels.
        const int left=325,top=335,w=179,h=153;
        using(var crop=b.Clone(new Rectangle(left,top,w,h),PixelFormat.Format32bppArgb)) {
            var green=new bool[w*h];var mask=new bool[w*h];
            // Restrict both colour seeds and their repair margin to the four
            // original faces. Portrait blue and the green attack bar are nearby
            // and must never participate in the green-pigment mask.
            Rectangle[] seedAreas={new Rectangle(338,343,65,61),new Rectangle(403,343,62,62),new Rectangle(358,409,62,69),new Rectangle(423,411,61,70)};
            Rectangle[] repairAreas={new Rectangle(336,339,70,70),new Rectangle(399,339,73,71),new Rectangle(353,404,72,81),new Rectangle(417,405,72,81)};
            for(int n=0;n<4;n++) {
                for(int y=0;y<h;y++)for(int x=0;x<w;x++){Color c=crop.GetPixel(x,y);green[y*w+x]=seedAreas[n].Contains(x+left,y+top)&&c.G-c.R>7&&c.G-c.B>3&&c.G>85&&c.R<170;}
                for(int y=1;y<h-1;y++)for(int x=1;x<w-1;x++)if(green[y*w+x])
                    for(int dy=-7;dy<=7;dy++)for(int dx=-7;dx<=7;dx++)if(dx*dx+dy*dy<=50&&x+dx>0&&x+dx<w-1&&y+dy>0&&y+dy<h-1&&repairAreas[n].Contains(x+dx+left,y+dy+top))mask[(y+dy)*w+x+dx]=true;
            }
            using(var repaired=Inpaint(crop,mask,1500))using(var g=Graphics.FromImage(b))g.DrawImageUnscaled(repaired,left,top);
        }
    }
    static void Stain(Bitmap b,double cx,double cy,double rx,double ry,double strength,int seed) {
        // Broken, feathered pigment follows the page margins. Several noise scales
        // avoid the hard circles or repeated geometric marks of a stamped texture.
        int left=Math.Max(0,(int)(cx-rx*1.5)),right=Math.Min(b.Width-1,(int)(cx+rx*1.5));
        int top=Math.Max(0,(int)(cy-ry*1.5)),bottom=Math.Min(b.Height-1,(int)(cy+ry*1.5));
        for(int y=top;y<=bottom;y++)for(int x=left;x<=right;x++) {
            double px=(x-cx)/rx,py=(y-cy)/ry;
            double warp=SoftNoise(x/9.0,y/8.0,seed)*0.26+SoftNoise(x/3.0,y/4.0,seed+11)*0.10;
            double radius=Math.Sqrt(px*px+py*py)+warp;
            double fade=Math.Max(0,1-radius);
            double pigment=0.48+0.45*SoftNoise(x/4.0,y/5.0,seed+23)+0.44*SoftNoise(x/13.0,y/11.0,seed+37)+0.22*Noise(x+seed,y);
            double t=fade*strength*Math.Max(0,pigment);
            if(t<=0)continue;
            Color c=b.GetPixel(x,y);if(c.A==0)continue;
            b.SetPixel(x,y,Mix(c,Color.FromArgb(c.A,132,108,72),t));
        }
    }
    static void Pencil(Graphics g,PointF[] points,int alpha,float width) {
        using(var pen=new Pen(Color.FromArgb(alpha,119,91,57),width)) {
            pen.StartCap=LineCap.Round;pen.EndCap=LineCap.Round;
            g.DrawCurve(pen,points,0.35f);
        }
    }
    static void Ornament(Bitmap b,Bitmap source,int left,int top,int width,int height,bool flipY,double opacity) {
        // Reuse the artist's original small leaf-shaped corner flourish. Retain
        // only its brown pencil pigment, so no rectangular paper patch is copied.
        for(int y=0;y<height;y++)for(int x=0;x<width;x++) {
            double sx=124+(1-x/(double)(width-1))*31;
            double sy=554+(flipY?1-y/(double)(height-1):y/(double)(height-1))*28;
            Color ink=Bilinear(source,sx,sy);
            double darkness=Math.Max(0,(190-(ink.R+ink.G+ink.B)/3.0)/110.0);
            double alpha=Math.Min(0.85,darkness*opacity);
            if(alpha<=0)continue;
            Color c=b.GetPixel(left+x,top+y);
            b.SetPixel(left+x,top+y,Mix(c,Color.FromArgb(c.A,119,91,57),alpha));
        }
    }
    static void PageWear(Bitmap b,Bitmap original) {
        // Warm grey-brown marks echo the original ochre border and the binding.
        // Water marks also cross the usable page, so the transparent grid keeps
        // the same aged paper beneath it instead of hiding a clean rectangular fill.
        Stain(b,161,469,16,71,0.24,13);Stain(b,151,563,30,20,0.26,31);
        Stain(b,336,576,58,11,0.18,57);Stain(b,485,573,19,23,0.23,71);
        Stain(b,495,375,11,31,0.09,77);Stain(b,245,334,33,9,0.12,83);
        Stain(b,672,373,10,29,0.12,101);Stain(b,871,340,84,8,0.14,109);
        Stain(b,1059,350,22,13,0.24,127);Stain(b,1096,452,12,67,0.28,149);
        Stain(b,1100,575,17,26,0.25,163);Stain(b,918,606,89,11,0.18,179);
        Stain(b,212,381,29,42,0.25,191);Stain(b,176,479,36,35,0.29,197);
        Stain(b,304,405,36,14,0.24,211);Stain(b,326,481,49,18,0.22,223);
        Stain(b,415,350,56,12,0.25,227);Stain(b,469,443,24,43,0.29,229);
        Stain(b,250,580,67,12,0.24,233);Stain(b,448,567,44,19,0.29,239);
        Stain(b,699,412,26,43,0.33,251);Stain(b,778,371,43,24,0.29,257);
        Stain(b,882,408,66,26,0.28,263);Stain(b,1008,365,53,18,0.27,269);
        Stain(b,1043,456,24,56,0.34,271);Stain(b,824,481,52,31,0.29,277);
        Stain(b,945,530,52,27,0.31,281);Stain(b,722,566,44,27,0.34,283);
        Stain(b,1056,578,35,21,0.33,293);Stain(b,872,590,77,11,0.27,307);
        Ornament(b,original,1058,357,31,27,true,0.64);
        Ornament(b,original,1068,591,31,22,false,0.52);
        using(var g=Graphics.FromImage(b)) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            // Uneven parallel strokes and short breaks read as page wear rather
            // than a second frame around the already framed backpack.
            Pencil(g,new[]{new PointF(698,342),new PointF(756,337),new PointF(808,336)},57,1.15f);
            Pencil(g,new[]{new PointF(821,336),new PointF(899,334),new PointF(979,339),new PointF(1032,345)},62,1.15f);
            Pencil(g,new[]{new PointF(1040,348),new PointF(1060,352),new PointF(1071,361)},59,1.1f);
            Pencil(g,new[]{new PointF(1093,402),new PointF(1097,438),new PointF(1099,471)},64,1.0f);
            Pencil(g,new[]{new PointF(1100,487),new PointF(1103,521),new PointF(1106,550)},74,1.1f);
            Pencil(g,new[]{new PointF(1103,553),new PointF(1105,568),new PointF(1106,578)},39,0.85f);
            Pencil(g,new[]{new PointF(1084,599),new PointF(1051,599),new PointF(1012,600)},62,1.1f);
            Pencil(g,new[]{new PointF(1001,601),new PointF(973,600),new PointF(950,603)},40,0.9f);
            Pencil(g,new[]{new PointF(140,526),new PointF(131,550),new PointF(127,561)},49,0.9f);
            Pencil(g,new[]{new PointF(177,568),new PointF(184,575),new PointF(199,575)},60,0.9f);
            Pencil(g,new[]{new PointF(284,575),new PointF(314,575),new PointF(344,576)},47,0.9f);
            Pencil(g,new[]{new PointF(376,578),new PointF(407,579),new PointF(433,580)},54,0.9f);
            Pencil(g,new[]{new PointF(469,576),new PointF(478,580),new PointF(487,578)},66,1.1f);
            // Small stray ink ticks are deliberately sparse and all stay on paper.
            Pencil(g,new[]{new PointF(482,565),new PointF(487,569),new PointF(490,569)},42,0.8f);
            Pencil(g,new[]{new PointF(1089,576),new PointF(1092,580),new PointF(1098,580)},65,1.0f);
            // Uneven short fibres, pressure scratches and small groups of ink
            // follow the page perspective without forming another rigid grid.
            Pencil(g,new[]{new PointF(187,391),new PointF(180,411),new PointF(174,424)},65,0.9f);
            Pencil(g,new[]{new PointF(175,433),new PointF(168,447),new PointF(163,450)},53,0.8f);
            Pencil(g,new[]{new PointF(251,408),new PointF(275,408),new PointF(299,411)},56,0.85f);
            Pencil(g,new[]{new PointF(318,484),new PointF(352,486),new PointF(375,485)},69,0.9f);
            Pencil(g,new[]{new PointF(389,482),new PointF(417,485),new PointF(438,485)},48,0.85f);
            Pencil(g,new[]{new PointF(477,391),new PointF(480,407),new PointF(479,423)},65,0.9f);
            Pencil(g,new[]{new PointF(485,439),new PointF(481,457),new PointF(483,469)},53,0.9f);
            Pencil(g,new[]{new PointF(225,576),new PointF(249,577),new PointF(271,576)},73,0.85f);
            Pencil(g,new[]{new PointF(684,389),new PointF(687,412),new PointF(685,432)},56,0.8f);
            Pencil(g,new[]{new PointF(723,369),new PointF(747,369),new PointF(760,371)},49,0.8f);
            Pencil(g,new[]{new PointF(818,386),new PointF(833,388),new PointF(850,388)},59,0.85f);
            Pencil(g,new[]{new PointF(936,368),new PointF(963,370),new PointF(983,372)},48,0.8f);
            Pencil(g,new[]{new PointF(1029,407),new PointF(1033,424),new PointF(1034,439)},61,0.85f);
            Pencil(g,new[]{new PointF(771,452),new PointF(793,454),new PointF(811,453)},55,0.8f);
            Pencil(g,new[]{new PointF(907,447),new PointF(926,446),new PointF(941,447)},47,0.75f);
            Pencil(g,new[]{new PointF(700,532),new PointF(701,547),new PointF(705,557)},68,0.85f);
            Pencil(g,new[]{new PointF(824,564),new PointF(847,563),new PointF(867,564)},58,0.8f);
            Pencil(g,new[]{new PointF(944,526),new PointF(960,527),new PointF(981,526)},55,0.8f);
            Pencil(g,new[]{new PointF(1032,556),new PointF(1046,557),new PointF(1066,559)},62,0.8f);
            Pencil(g,new[]{new PointF(750,596),new PointF(779,592),new PointF(803,592)},76,0.9f);
        }
    }
    public static void Book(string source,string output,string preview) {
        using(var sourceImage=new Bitmap(source))using(var b=new Bitmap(1280,720,PixelFormat.Format32bppArgb)) {
            using(var g=Graphics.FromImage(b))g.DrawImageUnscaled(sourceImage,0,0);
            // Replace the old opaque rectangular fill by a continuous page surface bounded by its original curved silhouette.
            using(var right=RightPage()) {
                for(int y=312;y<643;y++)for(int x=622;x<1112;x++)if(right.IsVisible(x+0.5f,y+0.5f))b.SetPixel(x,y,Paper(x,y,true));
            }
            RemoveOldActionFaces(b);
            RemovePlus(b,222,525);RemovePlus(b,327,528);RemovePlus(b,438,528);
            PageWear(b,sourceImage);
            // Keep the hand-drawn contour; never key out near-white interior paper.
            using(var outline=BookOutline())using(var silhouette=new Bitmap(1280,720,PixelFormat.Format32bppArgb)) {
                using(var maskGraphics=Graphics.FromImage(silhouette)) {maskGraphics.SmoothingMode=SmoothingMode.AntiAlias;maskGraphics.FillPath(Brushes.White,outline);}
                for(int y=0;y<720;y++)for(int x=0;x<1280;x++) {
                    int alpha=silhouette.GetPixel(x,y).A;
                    if(alpha==0) {b.SetPixel(x,y,Color.Transparent);continue;}
                    Color c=b.GetPixel(x,y);double l=0.2126*c.R+0.7152*c.G+0.0722*c.B;
                    double r=l+(c.R-l)*1.20,g=l+(c.G-l)*1.20,blue=l+(c.B-l)*1.20;
                    // A restrained contrast lift makes the original pencil edges and leather seams legible.
                    r=175+(r-175)*1.065;g=175+(g-175)*1.065;blue=175+(blue-175)*1.065;
                    b.SetPixel(x,y,Color.FromArgb(Clamp(alpha*c.A/255.0),Clamp(r),Clamp(g),Clamp(blue)));
                }
            }
            ExteriorUnmatte(b);ExteriorWhite(b);
            b.Save(output,ImageFormat.Png);Preview(b,preview,Color.FromArgb(53,65,63));
        }
    }
    static Color Bilinear(Bitmap s,double x,double y) {
        if(x<0||y<0||x>=s.Width-1||y>=s.Height-1)return Color.White;
        int ix=(int)x,iy=(int)y;return Mix(Mix(s.GetPixel(ix,iy),s.GetPixel(ix+1,iy),x-ix),Mix(s.GetPixel(ix,iy+1),s.GetPixel(ix+1,iy+1),x-ix),y-iy);
    }
    // Inverse homography: destination front-view UV -> source quadrilateral. Both assets are intentionally deprojected.
    static double[] Homography(PointF[] q) {
        double[,] a=new double[8,9];double[,] uv={{0,0},{1,0},{1,1},{0,1}};
        for(int i=0;i<4;i++) {double u=uv[i,0],v=uv[i,1],x=q[i].X,y=q[i].Y;int r=i*2;a[r,0]=u;a[r,1]=v;a[r,2]=1;a[r,6]=-u*x;a[r,7]=-v*x;a[r,8]=x;a[r+1,3]=u;a[r+1,4]=v;a[r+1,5]=1;a[r+1,6]=-u*y;a[r+1,7]=-v*y;a[r+1,8]=y;}
        for(int k=0;k<8;k++) {int best=k;for(int r=k+1;r<8;r++)if(Math.Abs(a[r,k])>Math.Abs(a[best,k]))best=r;for(int j=k;j<9;j++){double z=a[k,j];a[k,j]=a[best,j];a[best,j]=z;}double f=a[k,k];for(int j=k;j<9;j++)a[k,j]/=f;for(int r=0;r<8;r++)if(r!=k){f=a[r,k];for(int j=k;j<9;j++)a[r,j]-=f*a[k,j];}}
        var h=new double[8];for(int i=0;i<8;i++)h[i]=a[i,8];return h;
    }
    public static void Ink(string source,string output,int w,int h,int pad,PointF[] q,double strength) {
        using(var s=new Bitmap(source))using(var b=new Bitmap(w,h,PixelFormat.Format32bppArgb)) {
            double[] matrix=Homography(q);
            for(int y=0;y<h;y++)for(int x=0;x<w;x++) {
                double u=(x-pad)/(double)(w-1-pad*2),v=(y-pad)/(double)(h-1-pad*2),den=matrix[6]*u+matrix[7]*v+1;
                Color c=Bilinear(s,(matrix[0]*u+matrix[1]*v+matrix[2])/den,(matrix[3]*u+matrix[4]*v+matrix[5])/den);
                double dark=255-(c.R+c.G+c.B)/3.0;
                int alpha=Clamp(Math.Max(0,dark-8)*strength);
                if(x<2||y<2||x>=w-2||y>=h-2)alpha=0;
                // Store unmatted warm ink rather than premultiplying the source white into the edge.
                b.SetPixel(x,y,Color.FromArgb(alpha,91,75,53));
            }
            b.Save(output,ImageFormat.Png);
        }
    }
    public static void Actions(string source,string outputRoot,string previewPath) {
        // Individual cut polygons exclude both neighbours and the unrelated scrap in the source's upper-right corner.
        PointF[][] shapes={
            new[]{new PointF(0,39),new PointF(11,10),new PointF(24,0),new PointF(58,0),new PointF(65,6),new PointF(55,36),new PointF(47,49),new PointF(8,49),new PointF(0,45)},
            new[]{new PointF(62,35),new PointF(70,10),new PointF(81,0),new PointF(119,0),new PointF(127,7),new PointF(118,35),new PointF(108,49),new PointF(69,49),new PointF(61,44)},
            new[]{new PointF(122,38),new PointF(131,10),new PointF(142,0),new PointF(181,0),new PointF(190,8),new PointF(179,39),new PointF(169,52),new PointF(130,51),new PointF(121,45)},
            new[]{new PointF(186,40),new PointF(194,15),new PointF(203,5),new PointF(232,5),new PointF(244,12),new PointF(247,23),new PointF(242,42),new PointF(231,55),new PointF(199,55),new PointF(187,49)}
        };
        string[] names={"ActionStandby","ActionRotate","ActionFlip","ActionAdjust"};
        using(var s=new Bitmap(source))using(var strip=new Bitmap(448,112,PixelFormat.Format32bppArgb))using(var sg=Graphics.FromImage(strip)) {
            sg.Clear(Color.FromArgb(224,215,183));
            for(int i=0;i<4;i++)using(var b=new Bitmap(96,96,PixelFormat.Format32bppArgb))using(var path=new GraphicsPath()) {
                path.AddPolygon(shapes[i]);RectangleF bounds=path.GetBounds();double scale=Math.Min(82/bounds.Width,76/bounds.Height);
                for(int y=0;y<96;y++)for(int x=0;x<96;x++) {
                    double sx=(x-48)/scale+bounds.X+bounds.Width/2,sy=(y-48)/scale+bounds.Y+bounds.Height/2;
                    int coverage=0;for(int j=0;j<3;j++)for(int k=0;k<3;k++)if(path.IsVisible((float)(sx+(k-1)/3.0/scale),(float)(sy+(j-1)/3.0/scale)))coverage++;
                    if(coverage==0)continue;
                    Color c=Bilinear(s,sx,sy);double whiteness=Math.Min(c.R,Math.Min(c.G,c.B));double alpha=1;
                    if(whiteness>195)alpha=Math.Max(0,(253-whiteness)/58);
                    // Unmatte anti-aliased contours against the white source before reusing the icons over paper.
                    double r=alpha>0?(c.R-255*(1-alpha))/alpha:0,g=alpha>0?(c.G-255*(1-alpha))/alpha:0,blue=alpha>0?(c.B-255*(1-alpha))/alpha:0;
                    double l=(r+g+blue)/3;r=l+(r-l)*1.14;g=l+(g-l)*1.14;blue=l+(blue-l)*1.14;
                    b.SetPixel(x,y,Color.FromArgb(Clamp(alpha*coverage/9*255),Clamp(r*0.98),Clamp(g*0.98),Clamp(blue*0.98)));
                }
                b.Save(Path.Combine(outputRoot,names[i]+".png"),ImageFormat.Png);sg.DrawImageUnscaled(b,i*112+8,8);
            }
            strip.Save(previewPath,ImageFormat.Png);
        }
    }
    public static void UniformActions(string sourceRoot,string outputRoot,string previewPath) {
        string[] names={"ActionStandby","ActionRotate","ActionFlip","ActionAdjust"};
        Rectangle[] glyphRects={new Rectangle(28,26,43,43),new Rectangle(26,25,47,44),new Rectangle(25,28,49,40),new Rectangle(24,23,59,47)};
        var sources=new Bitmap[4];var glyphs=new Bitmap[4];Bitmap blank=null;
        try {
            for(int n=0;n<4;n++) {
                sources[n]=new Bitmap(Path.Combine(sourceRoot,names[n]+".png"));var mask=new bool[96*96];var raw=new bool[96*96];
                Rectangle rect=glyphRects[n];
                for(int y=rect.Top;y<rect.Bottom;y++)for(int x=rect.Left;x<rect.Right;x++){Color c=sources[n].GetPixel(x,y);raw[y*96+x]=c.A>240&&c.G<125&&c.R<106;}
                for(int y=rect.Top;y<rect.Bottom;y++)for(int x=rect.Left;x<rect.Right;x++)if(raw[y*96+x])
                    for(int dy=-2;dy<=2;dy++)for(int dx=-2;dx<=2;dx++)if(dx*dx+dy*dy<=5&&rect.Contains(x+dx,y+dy))mask[(y+dy)*96+x+dx]=true;
                using(var repaired=Inpaint(sources[n],mask,450)) {
                    if(n==0)blank=(Bitmap)repaired.Clone();
                    glyphs[n]=new Bitmap(96,96,PixelFormat.Format32bppArgb);
                    for(int y=rect.Top;y<rect.Bottom;y++)for(int x=rect.Left;x<rect.Right;x++)if(mask[y*96+x]) {
                        Color c=sources[n].GetPixel(x,y),bg=repaired.GetPixel(x,y);
                        double a=Math.Max(0,Math.Min(1,(bg.G-c.G-0.8)/Math.Max(12,bg.G-67.0)));
                        if(a<0.025)continue;
                        // Recover the original dark pigment, without carrying its
                        // old plate's colour or outside contour into the new shape.
                        glyphs[n].SetPixel(x,y,Color.FromArgb(Clamp(a*255),Clamp((c.R-bg.R*(1-a))/a),Clamp((c.G-bg.G*(1-a))/a),Clamp((c.B-bg.B*(1-a))/a)));
                    }
                }
            }
            // Each button shares every alpha pixel, the same slanted standby
            // outline and restrained surface wear; only its own symbol changes.
            Stain(blank,31,55,24,16,0.14,317);Stain(blank,65,34,14,9,0.13,331);
            using(var strip=new Bitmap(448,112,PixelFormat.Format32bppArgb))using(var sg=Graphics.FromImage(strip)) {
                sg.Clear(Color.FromArgb(224,215,183));
                for(int n=0;n<4;n++)using(var result=(Bitmap)blank.Clone()) {
                    double scale=n==3?0.88:1.0,offsetX=n==3?-3.5:0;
                    for(int y=0;y<96;y++)for(int x=0;x<96;x++) {
                        Color background=blank.GetPixel(x,y);if(background.A==0)continue;
                        Color glyph=Bilinear(glyphs[n],(x-48-offsetX)/scale+48,(y-48)/scale+48);
                        Color mixed=Mix(background,glyph,glyph.A/255.0);
                        result.SetPixel(x,y,Color.FromArgb(background.A,mixed.R,mixed.G,mixed.B));
                    }
                    result.Save(Path.Combine(outputRoot,names[n]+".png"),ImageFormat.Png);sg.DrawImageUnscaled(result,n*112+8,8);
                }
                strip.Save(previewPath,ImageFormat.Png);
            }
        } finally {if(blank!=null)blank.Dispose();for(int n=0;n<4;n++){if(sources[n]!=null)sources[n].Dispose();if(glyphs[n]!=null)glyphs[n].Dispose();}}
    }
    public static void Preview(Bitmap b,string output,Color background) {
        using(var p=new Bitmap(b.Width,b.Height,PixelFormat.Format32bppArgb))using(var g=Graphics.FromImage(p)) {g.Clear(background);g.DrawImageUnscaled(b,0,0);p.Save(output,ImageFormat.Png);}
    }
}
'@
$bookProject = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$bookOutput = Join-Path $bookProject 'Assets/Art/UI'
$bookLog = Join-Path $bookProject 'Logs'
[System.IO.Directory]::CreateDirectory($bookLog) | Out-Null
$bookOriginal = Join-Path $bookLog 'BookUiPolish-Original.png'
if ($Source) { $bookInput = [System.IO.Path]::GetFullPath($Source) }
elseif (Test-Path $bookOriginal) { $bookInput = $bookOriginal }
else { Copy-Item -LiteralPath (Join-Path $bookOutput 'BookSurface.png') -Destination $bookOriginal; $bookInput = $bookOriginal }
[BookUiPolish]::Book($bookInput,(Join-Path $bookOutput 'BookSurface.png'),(Join-Path $bookLog 'BookUiPolish-BookPreview.png'))
$bookCellCorners = [System.Drawing.PointF[]]@([System.Drawing.PointF]::new(70,83),[System.Drawing.PointF]::new(114,82),[System.Drawing.PointF]::new(120,111),[System.Drawing.PointF]::new(73,111))
if (Test-Path -LiteralPath (Join-Path $ReferenceRoot '网格.png')) { [BookUiPolish]::Ink((Join-Path $ReferenceRoot '网格.png'),(Join-Path $bookOutput 'BookGridCell.png'),128,96,8,$bookCellCorners,3.7) }
$bookFrameCorners = [System.Drawing.PointF[]]@([System.Drawing.PointF]::new(38,26),[System.Drawing.PointF]::new(225,22),[System.Drawing.PointF]::new(269,134),[System.Drawing.PointF]::new(33,133))
if (Test-Path -LiteralPath (Join-Path $ReferenceRoot '边框.png')) { [BookUiPolish]::Ink((Join-Path $ReferenceRoot '边框.png'),(Join-Path $bookOutput 'BookGridFrame.png'),512,320,10,$bookFrameCorners,4.2) }
$bookActionSources = Join-Path $bookLog 'BookUiPolish-ActionSources'
[System.IO.Directory]::CreateDirectory($bookActionSources) | Out-Null
if (Test-Path -LiteralPath (Join-Path $ReferenceRoot '操作.png')) {
    [BookUiPolish]::Actions((Join-Path $ReferenceRoot '操作.png'),$bookActionSources,(Join-Path $bookLog 'BookUiPolish-OriginalActionsPreview.png'))
} else {
    foreach ($bookActionName in @('ActionStandby','ActionRotate','ActionFlip','ActionAdjust')) {
        $bookActionSourcePath = Join-Path $bookActionSources ($bookActionName+'.png')
        if (-not (Test-Path -LiteralPath $bookActionSourcePath)) {
            $bookActionBackup = Join-Path $bookLog ('BookUiRound3-Baseline/Art/'+$bookActionName+'.png')
            if (-not (Test-Path -LiteralPath $bookActionBackup)) { throw 'The original action reference or the first-cut sprite backup is required.' }
            Copy-Item -LiteralPath $bookActionBackup -Destination $bookActionSourcePath
        }
    }
}
[BookUiPolish]::UniformActions($bookActionSources,$bookOutput,(Join-Path $bookLog 'BookUiPolish-ActionsPreview.png'))
Write-Output 'Prepared aged book with original ochre action backing and four standby-shaped operation icons; retained available grid/frame art.'
