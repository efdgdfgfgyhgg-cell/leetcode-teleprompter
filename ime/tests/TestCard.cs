using System.Drawing;

static class TestCard {
    public static Bitmap Draw(){
        var bmp=new Bitmap(860,240,System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using var g=Graphics.FromImage(bmp);
        g.Clear(Color.White);
        using var f=new Font("Consolas",21,FontStyle.Regular,GraphicsUnit.Pixel);
        g.DrawString("Practice problem / Python 3\n\nImplement exactly:  def twice(n):\nReturn n multiplied by two, using a single return statement.\nExample: twice(7) == 14. Do not include tests or imports.",f,Brushes.Black,28,28);
        return bmp;
    }
}
