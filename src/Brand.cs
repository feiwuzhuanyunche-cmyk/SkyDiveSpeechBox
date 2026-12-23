// SPDX-License-Identifier: MIT
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

class Brand
{
    static void Main()
    {
        using (var image = new Bitmap(128,128))
        using (var g = Graphics.FromImage(image))
        using (var path = new GraphicsPath())
        using (var png = new MemoryStream())
        using (var writer = new BinaryWriter(File.Create("bin/voice.ico")))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            path.AddArc(0,0,60,60,180,90);
            path.AddArc(68,0,60,60,270,90);
            path.AddArc(68,68,60,60,0,90);
            path.AddArc(0,68,60,60,90,90);
            path.CloseFigure();
            using (var fill = new LinearGradientBrush(new Rectangle(0,0,128,128),Color.FromArgb(95,83,240),Color.FromArgb(43,35,120),55))
                g.FillPath(fill,path);
            int[] heights = {12,40,74,38,14};
            for(int i=0;i<5;i++)
                using(var pen=new Pen(i==2 ? Color.FromArgb(112,249,208) : Color.White,12))
                {
                    pen.StartCap=pen.EndCap=LineCap.Round;
                    g.DrawLine(pen,24+i*20,64-heights[i]/2,24+i*20,64+heights[i]/2);
                }
            image.Save(png,ImageFormat.Png);
            writer.Write(new byte[]{0,0,1,0,1,0,128,128,0,0,1,0,32,0});
            writer.Write((int)png.Length);
            writer.Write(22);
            writer.Write(png.ToArray());
        }
    }
}
