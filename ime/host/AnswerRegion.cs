using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class CaptureGeometry {
    public static Rectangle Drag(Rectangle monitor,Point a,Point b)=>Rectangle.Intersect(monitor,
        Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y)));
    public static bool Allowed(Rectangle r)=>r.Width>=40&&r.Height>=32&&r.Width<=8192&&r.Height<=8192&&(long)r.Width*r.Height<=16_000_000;
    public static byte[] Png(Bitmap image){
        using var output=new MemoryStream();
        image.Save(output,ImageFormat.Png);
        if(output.Length>Qwen.MaxPng)throw new AnswerError("截图超过 6 MB，请缩小选区。");
        return output.ToArray();
    }
    public static Bitmap Grab(Rectangle r,TargetArea? direct=null){
        if(!Allowed(r)||!Screen.FromRectangle(r).Bounds.Contains(r))
            throw new AnswerError("请选择同一屏幕上的清晰题面，选区最小为 40 × 32 像素。");
        if(direct!=null&&(direct.Region!=r||!direct.Active()))throw new AnswerError("题面窗口已变化，未发送。请重新框选。");
        var bitmap=new Bitmap(r.Width,r.Height,PixelFormat.Format24bppRgb);
        try{
            using(var g=Graphics.FromImage(bitmap))g.CopyFromScreen(r.Location,Point.Empty,r.Size,CopyPixelOperation.SourceCopy);
            if(direct!=null&&!direct.Active())throw new AnswerError("截图时窗口发生变化，未发送。");
            return bitmap;
        }catch{bitmap.Dispose();throw;}
    }
}

// The optional one-press path is restricted to the exact foreground window
// and the physical pixels confirmed by the user in this process. Never persist.
sealed record TargetArea(nint Window,uint Pid,uint Dpi,Rectangle Frame,Rectangle Region){
    [StructLayout(LayoutKind.Sequential)] struct NativeRect {internal int l,t,r,b;}
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint window,out NativeRect rect);
    [DllImport("user32.dll")] static extern bool GetClientRect(nint window,out NativeRect rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(nint window,ref Point p);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window,out uint pid);
    [DllImport("user32.dll")] static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint window,uint what);
    [DllImport("user32.dll")] static extern nint GetWindow(nint window,uint what);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint window,int attribute,out int cloaked,int size);
    static Rectangle AsRect(NativeRect r)=>Rectangle.FromLTRB(r.l,r.t,r.r,r.b);
    internal bool Matches(nint handle,uint process,uint scale,Rectangle frame,bool clear)=>
        handle!=0&&Window==handle&&process==Pid&&Dpi==scale&&Frame==frame&&clear&&Frame.Contains(Region);
    static bool Clear(nint window,Rectangle area){
        if(window==0||IsIconic(window)||!IsWindowVisible(window))return false;
        if(!GetClientRect(window,out var bounds))return false;
        var start=Point.Empty;
        if(!ClientToScreen(window,ref start)||!new Rectangle(start,AsRect(bounds).Size).Contains(area))return false;
        // Block overlays and floating tool windows, even when click-through.
        var other=GetWindow(window,3); // GW_HWNDPREV
        int budget=512;
        for(;other!=0&&budget-->0;other=GetWindow(other,3)){
            if(!IsWindowVisible(other)||IsIconic(other))continue;
            if(DwmGetWindowAttribute(other,14,out var hidden,sizeof(int))==0&&hidden!=0)continue;
            if(!GetWindowRect(other,out var top)||AsRect(top).IntersectsWith(area))return false;
        }
        if(other!=0)return false;
        foreach(int x in new[]{area.Left+1,area.Left+area.Width/2,area.Right-2})
            foreach(int y in new[]{area.Top+1,area.Top+area.Height/2,area.Bottom-2})
                if(GetAncestor(WindowFromPoint(new Point(x,y)),2)!=window)return false;
        return true;
    }
    internal static TargetArea? TryBind(nint original,Rectangle region){
        if(original==0||GetForegroundWindow()!=original||!GetWindowRect(original,out var r))return null;
        GetWindowThreadProcessId(original,out var pid);
        if(pid==0||!Clear(original,region))return null;
        return new(original,pid,GetDpiForWindow(original),AsRect(r),region);
    }
    internal bool Active(){
        var active=GetForegroundWindow();
        if(active!=Window||!GetWindowRect(active,out var r))return false;
        GetWindowThreadProcessId(active,out var pid);
        return Matches(active,pid,GetDpiForWindow(active),AsRect(r),Clear(active,Region));
    }
}
