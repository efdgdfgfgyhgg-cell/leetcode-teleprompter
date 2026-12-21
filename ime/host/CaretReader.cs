using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using Rect=System.Windows.Rect;

sealed record CaretHint(Rectangle Caret,FollowMatch Match);

// Read-only UI Automation. Never ask for a document value, use the clipboard,
// send keystrokes or attach to another input thread.
static class CaretReader {
    [StructLayout(LayoutKind.Sequential)]
    struct GuiInfo {
        public int size,flags;
        public nint active,focus,capture,menu,move,caret;
        public int left,top,right,bottom;
    }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref GuiInfo info);
    [DllImport("user32.dll")] static extern bool ClientToScreen(nint handle,ref Point pt);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint handle,out int pid);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint child,uint kind);
    [DllImport("user32.dll")] static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint handle,out NativeRect bounds);
    [StructLayout(LayoutKind.Sequential)] struct NativeRect {public int l,t,r,b;}
    internal static Rectangle SystemCaret(nint window){
        var g=new GuiInfo {size=Marshal.SizeOf<GuiInfo>()};
        if(!GetGUIThreadInfo(0,ref g)||g.active!=window||g.caret==0||g.bottom<=g.top||
            GetAncestor(g.caret,2)!=window)return Rectangle.Empty;
        var p=new Point(g.left,g.top);
        return ClientToScreen(g.caret,ref p)?new Rectangle(p.X,p.Y,1,g.bottom-g.top):Rectangle.Empty;
    }
    static Rectangle TextCaret(TextPatternRange caret){
        static Rectangle Edge(Rect[] boxes,bool right){
            if(boxes.Length==0)return Rectangle.Empty;
            var r=right?boxes[^1]:boxes[0];
            if(r.IsEmpty||r.Height<2||r.Height>240)return Rectangle.Empty;
            return new((int)Math.Round(right?r.Right:r.Left),(int)Math.Round(r.Top),1,(int)Math.Ceiling(r.Height));
        }
        var rects=caret.GetBoundingRectangles();
        if(rects.Length==1&&rects[0].Width<=6){
            var direct=Edge(rects,false);
            if(!direct.IsEmpty)return direct;
        }
        var next=caret.Clone();
        if(next.MoveEndpointByUnit(TextPatternRangeEndpoint.End,TextUnit.Character,1)>0){
            var left=Edge(next.GetBoundingRectangles(),false);
            if(!left.IsEmpty)return left;
        }
        var previous=caret.Clone();
        if(previous.MoveEndpointByUnit(TextPatternRangeEndpoint.Start,TextUnit.Character,-1)>=0||
           previous.GetText(2).IndexOfAny(new[]{'\r','\n'})>=0)return Rectangle.Empty;
        return Edge(previous.GetBoundingRectangles(),true);
    }
    internal static bool Current(nint window,Rectangle caret){
        if(window==0||TargetArea.GetForegroundWindow()!=window||!GetWindowRect(window,out var bounds))return false;
        var p=new Point(caret.Left,caret.Top+caret.Height/2);
        return p.X>=bounds.l&&p.X<bounds.r&&p.Y>=bounds.t&&p.Y<bounds.b&&
            GetAncestor(WindowFromPoint(p),2)==window;
    }
    internal static bool Editor(AutomationElement field,string client){
        var p=field.Current;
        if(p.ControlType==ControlType.Edit||p.ControlType==ControlType.Document)return true;
        if(client!="飞书"||p.FrameworkId!="Chrome"||p.ControlType!=ControlType.Group)return false;
        string c=" "+p.ClassName+" ";
        return c.Contains(" editor-kit-container ")||c.Contains(" innerdocbody ")||c.Contains(" ProseMirror ")||
            c.Contains(" lark-editor ")||c.Contains(" zone-container ");
    }
    internal static CaretHint? Read(nint window,string code,bool whole,string client="",bool geometryOnly=false,bool python=false){
        if(window==0||window!=TargetArea.GetForegroundWindow())return null;
        GetWindowThreadProcessId(window,out int pid);
        if(pid<=0||pid==Environment.ProcessId)return null;
        var field=AutomationElement.FocusedElement;
        if(field==null)return null;
        var props=field.Current;
        if(!Editor(field,client)||!props.HasKeyboardFocus||
           props.IsOffscreen||!props.IsEnabled||props.ProcessId!=pid||
           field.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty,true) is not false)return null;
        if(!field.TryGetCurrentPattern(TextPattern.Pattern,out var raw))return null;
        var text=(TextPattern)raw;
        var selections=text.GetSelection();
        if(selections.Length!=1)return null;
        var caret=selections[0];
        if(caret.CompareEndpoints(TextPatternRangeEndpoint.Start,caret,TextPatternRangeEndpoint.End)!=0)return null;
        var readOnly=caret.GetAttributeValue(TextPattern.IsReadOnlyAttribute);
        if(readOnly is true)return null;
        if(field.TryGetCurrentPattern(ValuePattern.Pattern,out var value)){
            if(((ValuePattern)value).Current.IsReadOnly)return null;
        }else if(readOnly is not false)return null;
        var box=SystemCaret(window);
        if(box.IsEmpty&&client=="飞书")box=ClientCaret.AccessibleCaret(window);
        if(box.IsEmpty)box=TextCaret(caret);
        var rect=props.BoundingRectangle;
        rect.Inflate(5,5);
        if(box.Height<2||box.Height>240||!rect.Contains(box.X,box.Y+box.Height/2)||!Current(window,box))return null;
        if(geometryOnly)return new CaretHint(box,new FollowMatch(0,""));
        var prefix=caret.Clone();
        prefix.MoveEndpointByUnit(TextPatternRangeEndpoint.Start,TextUnit.Character,-FollowMatch.Limit);
        if(!field.Current.HasKeyboardFocus||field.Current.IsPassword||!Current(window,box))return null;
        var match=FollowMatch.Find(code,prefix.GetText(FollowMatch.Limit+1),whole,python);
        return match==null||!field.Current.HasKeyboardFocus?null:new CaretHint(box,match);
    }
}
