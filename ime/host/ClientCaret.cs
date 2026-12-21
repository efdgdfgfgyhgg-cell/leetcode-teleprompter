using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Forms;
using System.Buffers;

// Geometry-only fallback for desktop chat composers. The only state retained
// between samples is the location of narrow vertical strokes, never the bitmap.
sealed class ClientCaret {
    HashSet<Rectangle>? previous;
    readonly Dictionary<Rectangle,long> changes=new();
    Rectangle active,band;
    long lastSeen,lastAccessibilityCheck;
    bool visible;
    readonly LineProgress progress=new();
    internal CaretHint? Read(nint window,string client,string reference,bool whole){
        if(client is not ("微信" or "飞书")||TargetArea.GetForegroundWindow()!=window)return null;
        var field=AutomationElement.FocusedElement;
        if(field==null)return null;
        var props=field.Current;
        CaretReader.GetWindowThreadProcessId(window,out var pid);
        if(props.ProcessId!=pid||props.IsPassword||!props.IsEnabled||props.IsOffscreen||!props.HasKeyboardFocus)return null;
        // Only the main desktop editor surface is eligible; never try to infer
        // text from a dialog, a search field or a failed password-field check.
        if(client=="微信"){
            if(props.ControlType!=ControlType.Window||!props.ClassName.StartsWith("Qt",StringComparison.Ordinal)||
               props.NativeWindowHandle!=window||props.Name is not ("微信" or "Weixin" or "WeChat"))return null;
        }else if(!CaretReader.Editor(field,client))return null;
        var region=Region(window,client);
        if(region.IsEmpty)return null;
        if(band!=region){
            band=region;previous=null;changes.Clear();active=Rectangle.Empty;progress.Reset();
        }
        var box=SystemOrVisual(window,region);
        if(box.IsEmpty||!CurrentClient(window,box))return null;
        var match=progress.Move(box,reference,whole);
        return match==null?null:new CaretHint(box,match);
    }
    static bool CurrentClient(nint window,Rectangle box)=>TargetArea.GetForegroundWindow()==window&&CaretReader.Current(window,box);
    Rectangle SystemOrVisual(nint window,Rectangle region){
        var system=CaretReader.SystemCaret(window);
        if(system.IsEmpty&&Environment.TickCount64-lastAccessibilityCheck>=550){
            lastAccessibilityCheck=Environment.TickCount64;
            system=AccessibleCaret(window);
        }
        if(!system.IsEmpty&&region.Contains(system)){
            lastAccessibilityCheck=0;
            return system;
        }
        // Once located, limit the scan to a few lines around the insertion point.
        var area=active.IsEmpty?region:Rectangle.Intersect(region,new Rectangle(region.Left,active.Top-3*active.Height,region.Width,7*active.Height));
        var bars=Strokes(area);
        if(TargetArea.GetForegroundWindow()!=window)return Rectangle.Empty;
        return Observe(bars,Environment.TickCount64);
    }
    internal Rectangle Observe(HashSet<Rectangle> bars,long now){
        var old=previous;previous=bars;
        if(old==null)return Rectangle.Empty;
        if(!active.IsEmpty&&now-lastSeen>1850){
            active=Rectangle.Empty;changes.Clear();progress.Reset();
        }
        if(active.IsEmpty){
            old.SymmetricExceptWith(bars);
            if(old.Count>18||changes.Count>160){changes.Clear();return Rectangle.Empty;}
            Rectangle found=Rectangle.Empty;
            foreach(var change in old){
                if(change.Width>4||change.Height<13||change.Height>52)continue;
                if(changes.TryGetValue(change,out var at)&&now-at>=230&&now-at<=1100){
                    if(!found.IsEmpty){changes.Clear();return Rectangle.Empty;}
                    found=change;
                }
                changes[change]=now;
            }
            if(!found.IsEmpty){
                active=found;lastSeen=now;visible=bars.Contains(found);changes.Clear();
            }
            return active;
        }
        bool present=bars.Contains(active);
        if(present!=visible){lastSeen=now;visible=present;}
        if(!present){
            Rectangle next=Rectangle.Empty;
            foreach(var b in bars){
                if(old.Contains(b)||Math.Abs(b.Height-active.Height)>1||Math.Abs(b.Width-active.Width)>1||
                    Math.Abs(b.Y-active.Y)>active.Height*2)continue;
                if(!next.IsEmpty)return Rectangle.Empty;
                next=b;
            }
            if(!next.IsEmpty){
                active=next;lastSeen=now;visible=true;
            }
        }
        return active;
    }
    [StructLayout(LayoutKind.Sequential)] struct Bounds {public int l,t,r,b;}
    [DllImport("user32.dll")] static extern bool GetClientRect(nint w,out Bounds rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(nint w,ref Point p);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(nint w);
    [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(nint window,uint obj,ref Guid id,
        [MarshalAs(UnmanagedType.Interface)]out Accessibility.IAccessible? accessible);
    internal static Rectangle AccessibleCaret(nint window){
        try{
            var id=typeof(Accessibility.IAccessible).GUID;
            if(AccessibleObjectFromWindow(window,0xfffffff8,ref id,out var obj)!=0||obj==null)return Rectangle.Empty;
            obj.accLocation(out int x,out int y,out int width,out int height,0);
            var r=new Rectangle(x,y,Math.Max(width,1),height);
            if(height>=8&&height<=108&&width<=8&&CaretReader.Current(window,r))return r;
        }catch(Exception e)when(e is COMException or InvalidCastException or ArgumentException){}
        return Rectangle.Empty;
    }
    internal static string Client(nint window){
        CaretReader.GetWindowThreadProcessId(window,out int pid);
        if(pid<=0||pid==Environment.ProcessId)return "";
        using var process=Process.GetProcessById(pid);
        return process.ProcessName.ToLowerInvariant() switch {
            "weixin" or "wechat"=>"微信",
            "feishu" or "lark"=>"飞书",
            _=>""
        };
    }
    internal static Rectangle Region(nint window,string app){
        if(!GetClientRect(window,out var rect))return Rectangle.Empty;
        var pos=Point.Empty;
        if(!ClientToScreen(window,ref pos))return Rectangle.Empty;
        double scale=GetDpiForWindow(window)/96.0;
        if(scale<=0||rect.r<320*scale||rect.b<280*scale)return Rectangle.Empty;
        var left=pos.X+(int)(Math.Min(rect.r*0.24,235*scale));
        var top=pos.Y+rect.b-Math.Min(rect.b*46/100,(int)((app=="微信"?330:300)*scale));
        // Include the insertion row of an expanded composer when it was clicked
        // above the normal lower band. A pointer alone never produces a hint.
        var pointer=Cursor.Position;
        if(app=="微信"&&pointer.X>=left&&pointer.X<pos.X+rect.r&&pointer.Y>pos.Y+rect.b/2&&pointer.Y<top)
            top=pos.Y+rect.b/2;
        var area=Rectangle.FromLTRB(left,top,pos.X+rect.r-6,pos.Y+rect.b-8);
        return Rectangle.Intersect(area,Screen.FromHandle(window).Bounds);
    }
    internal static HashSet<Rectangle> Strokes(Rectangle region,Action<int,int,int>? diagnostic=null){
        var set=new HashSet<Rectangle>();
        int w=region.Width,h=region.Height;
        if(w<15||h<20||(long)w*h>6_000_000)return set;
        var pixels=ArrayPool<int>.Shared.Rent(w*h);
        var pin=GCHandle.Alloc(pixels,GCHandleType.Pinned);
        try{
            using var bmp=new Bitmap(w,h,w*4,PixelFormat.Format32bppRgb,pin.AddrOfPinnedObject());
            using(var g=Graphics.FromImage(bmp))g.CopyFromScreen(region.Location,Point.Empty,region.Size);
            if(diagnostic!=null){
                int changes=0,bars=0,stripes=0;
                for(int i=1;i<w*h;i++){
                    if(pixels[i]!=pixels[i-1])changes++;
                    if(Distance(pixels[i],pixels[i-1])>100)bars++;
                    if(i>w*16&&pixels[i]==pixels[i-16*w]&&Distance(pixels[i],pixels[i-1])>100&&
                        Distance(pixels[i-w*16],pixels[i-w*16-1])>100)stripes++;
                }
                diagnostic(changes,bars,stripes);
            }
            for(int x=3;x<w-4;x++){
                int start=0;
                for(int y=1;y<=h;y++){
                    int i=y*w+x;
                    if(y<h&&pixels[i]==pixels[i-w])continue;
                    int size=y-start;
                    if(size>=10&&size<=84&&start>0&&y<h){
                        int p=(start+size/2)*w+x;
                        int bar=pixels[p];
                        if(pixels[p-1]!=bar&&pixels[p+4]!=bar){
                            int width=1;
                            while(width<4&&pixels[p+width]==bar)width++;
                            int before=pixels[start*w+x-w],after=pixels[i];
                            if(Distance(bar,before)>35&&Distance(bar,after)>35&&
                               Distance(bar,pixels[p+width])>45){
                                // A subpixel edge can yield a second, lighter vertical run.
                                // Treat contiguous strips at the same height as one caret.
                                var stroke=new Rectangle(region.X+x,region.Y+start,width,size);
                                for(int k=1;k<=4-width;k++){
                                    var adjacent=new Rectangle(stroke.X-k,stroke.Y,k,size);
                                    if(!set.Remove(adjacent))continue;
                                    stroke=Rectangle.Union(stroke,adjacent);break;
                                }
                                set.Add(stroke);
                            }
                        }
                    }
                    start=y;
                }
            }
            return set;
        }finally{pin.Free();ArrayPool<int>.Shared.Return(pixels,true);}
    }
    static int Distance(int a,int b)=>Math.Abs((a&255)-(b&255))+Math.Abs(((a>>8)&255)-((b>>8)&255))+Math.Abs(((a>>16)&255)-((b>>16)&255));
}
