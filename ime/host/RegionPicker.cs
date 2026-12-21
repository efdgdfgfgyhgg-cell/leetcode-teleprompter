using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Only acquire the final rectangle, at mouse-up, while the verified capture
// exclusion is still in effect. No time gap for a new foreground window.
sealed class RegionPicker:Form {
    [StructLayout(LayoutKind.Sequential)]
    struct CursorInfo {
        internal int Size,Flags;
        internal nint Handle;
        internal Point Position;
    }
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo info);
    // Cursor.Current is thread-local. Read the actual pointer over the source
    // application before minimizing the host or opening the selection window.
    internal static nint PointerHandle(){
        var info=new CursorInfo{Size=Marshal.SizeOf<CursorInfo>()};
        return GetCursorInfo(ref info)?info.Handle:0;
    }
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(nint window,uint affinity);
    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(nint window,out uint affinity);
    internal bool Protected=>IsHandleCreated&&GetWindowDisplayAffinity(Handle,out uint flag)&&flag==0x11;
    internal byte[]? ImageBytes;
    internal string? Failure;
    readonly bool acquire;
    readonly Rectangle desktop;
    Point? anchor;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Rectangle Selected {get;private set;}
    public RegionPicker(Rectangle monitor,bool acquire=false,nint pointer=0){
        this.acquire=acquire;
        desktop=monitor;Text="框选题面";
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
        AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;Bounds=monitor;
        BackColor=Color.FromArgb(15,24,43);Opacity=.42;TransparencyKey=Color.Fuchsia;
        DoubleBuffered=true;KeyPreview=true;
        // Cursor(IntPtr) borrows the original handle, preserving the theme,
        // animation and hotspot without replacing any system cursor.
        if(pointer!=0)Cursor=new Cursor(pointer);
    }
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        if(OperatingSystem.IsWindowsVersionAtLeast(10,0,19041))SetWindowDisplayAffinity(Handle,0x11);
    }
    protected override void SetVisibleCore(bool visible){
        if(visible){
            _=Handle;
            if(!Protected)throw new AnswerError("无法确认框选保护，已停止截图。");
        }
        base.SetVisibleCore(visible);
        if(visible&&Bounds.Contains(Cursor.Position))Cursor.Current=Cursor;
    }
    protected override void WndProc(ref Message m){
        const int WM_SETCURSOR=0x0020;
        if(m.Msg==WM_SETCURSOR&&m.WParam==Handle){
            Cursor.Current=Cursor;
            m.Result=1;
            return;
        }
        base.WndProc(ref m);
    }
    protected override void OnShown(EventArgs e){
        Bounds=desktop;Activate();
        if(Bounds.Contains(Cursor.Position))Cursor.Current=Cursor;
        base.OnShown(e);
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        if(!Selected.IsEmpty){
            var local=RectangleToClient(Selected);
            e.Graphics.FillRectangle(Brushes.Fuchsia,local);
            using var pen=new Pen(Color.LightSkyBlue,3);
            e.Graphics.DrawRectangle(pen,local);
        }
        if(!Protected)return;
        string tip=anchor.HasValue?$"{Selected.Width} × {Selected.Height}     松开即发给千问     Esc 取消":"框选题目，松开即发给千问     ·     Esc 或右键取消";
        using var font=new Font("Microsoft YaHei UI",14,FontStyle.Bold,GraphicsUnit.Point);
        var size=e.Graphics.MeasureString(tip,font);
        var textBox=new RectangleF((ClientSize.Width-size.Width)/2-15,24,size.Width+30,size.Height+20);
        e.Graphics.FillRectangle(Brushes.Black,textBox);
        e.Graphics.DrawString(tip,font,Brushes.White,textBox.Left+15,textBox.Top+10);
    }
    internal void BeginSelection(Point screen){
        anchor=screen;Capture=true;Cursor.Current=Cursor;
        Selected=Rectangle.Empty;Invalidate();
    }
    internal void FinishSelection(Point screen){
        if(anchor==null)return;
        Selected=CaptureGeometry.Drag(desktop,anchor.Value,screen);
        anchor=null;Capture=false;
        if(!CaptureGeometry.Allowed(Selected)){Selected=Rectangle.Empty;Invalidate();return;}
        if(acquire){
            try{
                if(!Protected||TargetArea.GetForegroundWindow()!=Handle)throw new AnswerError("框选保护或焦点已变化，没有发送图片。");
                using var image=CaptureGeometry.Grab(Selected);
                if(!Protected||TargetArea.GetForegroundWindow()!=Handle)throw new AnswerError("截图期间窗口发生变化，没有发送图片。");
                ImageBytes=CaptureGeometry.Png(image);
            }catch(Exception e){
                Failure=e is AnswerError?e.Message:"未能读取选区，没有发送图片。";
                CancelSelection();return;
            }
        }
        DialogResult=DialogResult.OK;
    }
    protected override void Dispose(bool disposing){
        if(disposing&&ImageBytes!=null){Array.Clear(ImageBytes);ImageBytes=null;}
        base.Dispose(disposing);
    }
    internal void CancelSelection(){anchor=null;Capture=false;Selected=Rectangle.Empty;DialogResult=DialogResult.Cancel;}
    protected override void OnMouseDown(MouseEventArgs e){
        if(e.Button==MouseButtons.Right)CancelSelection();
        else if(e.Button==MouseButtons.Left)BeginSelection(PointToScreen(e.Location));
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(anchor==null)return;
        Selected=CaptureGeometry.Drag(desktop,anchor.Value,PointToScreen(e.Location));Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e){
        if(e.Button==MouseButtons.Left)FinishSelection(PointToScreen(e.Location));
    }
    protected override void OnKeyDown(KeyEventArgs e){
        if(e.KeyCode==Keys.Escape){e.Handled=true;CancelSelection();}
        else base.OnKeyDown(e);
    }
    protected override void OnDeactivate(EventArgs e){
        if(Visible&&DialogResult==DialogResult.None)CancelSelection();
        base.OnDeactivate(e);
    }
}
