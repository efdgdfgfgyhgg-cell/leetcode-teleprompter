using System;
using System.Drawing;
using System.Windows.Forms;

// A live translucent selector. It holds no screenshot. Pixels are acquired
// only from the final physical region after this window has been dismissed.
sealed class RegionPicker:Form {
    readonly Rectangle desktop;
    Point? anchor;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Rectangle Selected {get;private set;}
    public RegionPicker(Rectangle monitor){
        desktop=monitor;Text="框选题面";
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
        AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;Bounds=monitor;
        BackColor=Color.FromArgb(15,24,43);Opacity=.42;TransparencyKey=Color.Fuchsia;
        DoubleBuffered=true;Cursor=Cursors.Cross;KeyPreview=true;
    }
    protected override void OnShown(EventArgs e){Bounds=desktop;Activate();base.OnShown(e);}
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        if(!Selected.IsEmpty){
            var local=RectangleToClient(Selected);
            e.Graphics.FillRectangle(Brushes.Fuchsia,local);
            using var pen=new Pen(Color.LightSkyBlue,3);
            e.Graphics.DrawRectangle(pen,local);
        }
        string tip=anchor.HasValue?$"{Selected.Width} × {Selected.Height}     松开预览     Esc 取消":"拖动框选题目     ·     Esc 或右键取消";
        using var font=new Font("Microsoft YaHei UI",14,FontStyle.Bold,GraphicsUnit.Point);
        var size=e.Graphics.MeasureString(tip,font);
        var textBox=new RectangleF((ClientSize.Width-size.Width)/2-15,24,size.Width+30,size.Height+20);
        e.Graphics.FillRectangle(Brushes.Black,textBox);
        e.Graphics.DrawString(tip,font,Brushes.White,textBox.Left+15,textBox.Top+10);
    }
    internal void BeginSelection(Point screen){anchor=screen;Capture=true;Selected=Rectangle.Empty;Invalidate();}
    internal void FinishSelection(Point screen){
        if(anchor==null)return;
        Selected=CaptureGeometry.Drag(desktop,anchor.Value,screen);
        anchor=null;Capture=false;
        if(!CaptureGeometry.Allowed(Selected)){Selected=Rectangle.Empty;Invalidate();return;}
        DialogResult=DialogResult.OK;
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
