using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NourLauncher {
    // Draws a few shapes the way Windows supplies icons, and looks at the tiles made from them.
    internal static class IconArtTests {
        static int count;
        static void Check(bool ok,string label){if(!ok)throw new Exception("FAIL: "+label);Console.WriteLine("PASS: "+label);count++;}
        static IconPixels Paint(Func<double,double,Color> at){
            const int n=256;var data=new byte[n*n*4];
            for(int y=0;y<n;y++)for(int x=0;x<n;x++){var c=at(x+.5-n/2,y+.5-n/2);int i=(y*n+x)*4;data[i]=c.B;data[i+1]=c.G;data[i+2]=c.R;data[i+3]=c.A;}
            return new IconPixels(n,n,data);
        }
        static Color Pixel(BitmapSource b,int x,int y){
            var p=IconPixels.FromSource(b);int i=(y*p.Width+x)*4;return Color.FromArgb(p.Data[i+3],p.Data[i+2],p.Data[i+1],p.Data[i]);
        }
        static bool Near(Color c,Color d,int by){return c.A>250 && Math.Abs(c.R-d.R)<=by && Math.Abs(c.G-d.G)<=by && Math.Abs(c.B-d.B)<=by;}
        [STAThread] public static int Main(){
            Color none=Color.FromArgb(0,0,0,0),red=Color.FromRgb(200,40,40),white=Color.FromRgb(255,255,255),black=Color.FromRgb(10,10,10);
            var square=Paint((x,y)=>Math.Abs(x)<100 && Math.Abs(y)<100?red:none);
            var round=Paint((x,y)=>x*x+y*y<110*110?red:none);
            var dark=Paint((x,y)=>Math.Abs(x)+Math.Abs(y)<90?black:none);
            var light=Paint((x,y)=>Math.Abs(x)+Math.Abs(y)<90?white:none);
            Check(IconArt.Read(square).Kind==IconArt.Kind.Square,"square artwork is recognised");
            Check(IconArt.Read(round).Kind==IconArt.Kind.Round,"a round logo is recognised");
            Check(IconArt.Read(dark).Kind==IconArt.Kind.Loose,"a loose shape is recognised");
            var t=IconArt.Tile;int left=(int)t.X+8,middle=(int)(t.X+t.Width/2),centre=(int)(t.Y+t.Height/2);
            foreach(var pair in new[]{Tuple.Create("square",square),Tuple.Create("round",round),Tuple.Create("dark",dark),Tuple.Create("light",light)}){
                var tile=IconArt.Make(pair.Item2,null);
                Check(tile.IsFrozen && tile.PixelWidth==IconArt.Canvas && tile.PixelHeight==IconArt.Canvas,pair.Item1+" icon gives a tile of the common size");
                bool same=Pixel(tile,left,centre).A>250 && Pixel(tile,(int)t.Right-9,centre).A>250 && Pixel(tile,middle,(int)t.Y+8).A>250 && Pixel(tile,middle,(int)t.Bottom-9).A>250;
                Check(same && Pixel(tile,(int)t.X+1,(int)t.Y+1).A<128,pair.Item1+" icon fills the same rounded tile");
            }
            Check(Near(Pixel(IconArt.Make(square,null),left,centre),red,30),"square artwork fills its tile");
            Check(Near(Pixel(IconArt.Make(round,null),(int)t.X+16,(int)t.Y+16),red,40),"a round logo continues to the corners");
            var behind=Pixel(IconArt.Make(light,null),left,centre);Check(behind.R<120 && behind.G<120,"a white shape stands on a dark tile");
            behind=Pixel(IconArt.Make(dark,null),left,centre);Check(behind.R>200 && behind.G>200,"a dark shape stands on a light tile");
            // Half transparent red, once premultiplied and once not.
            var before=IconPixels.FromShell(2,1,new byte[]{0,0,100,128,0,0,200,255});var straight=IconPixels.FromShell(2,1,new byte[]{0,0,200,128,0,0,200,255});
            Check(Math.Abs(before.Data[2]-199)<=1 && straight.Data[2]==200,"both kinds of transparency are read correctly");
            Check(IconPixels.FromShell(1,1,new byte[]{1,2,3,0}).Data[3]==255,"an icon without transparency is solid");
            var plain=IconArt.Plain(square);Check(plain.IsFrozen && plain.PixelWidth<=128,"the original icon is kept beside its tile");
            var entry=new Entry{Icon=plain,Tile=IconArt.Make(square,null)};
            Check(IconView.Choose(entry,true)==entry.Tile && IconView.Choose(entry,false)==plain && IconView.Choose(new Entry{Icon=plain},true)==plain,"the setting chooses between tile and icon");
            Console.WriteLine(count+" icon tile checks passed");return 0;
        }
    }
}
