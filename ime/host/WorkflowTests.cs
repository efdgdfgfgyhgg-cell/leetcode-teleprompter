using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using System.Windows.Controls;

partial class Practice {
    async Task TestToolbar(Report report){
        await Task.Delay(140);
        var initialWidth=Width;
        Width=MinWidth;
        await Task.Delay(220);
        var right=protect.TranslatePoint(new Point(protect.ActualWidth,0),this).X;
        report.Add("small-screen-toolbar",Refresh(),right<ActualWidth-12&&snap.ActualWidth>145&&editor.ActualWidth>630);
        Width=initialWidth;
        await Task.Delay(220);
        question.IsDropDownOpen=true;await Task.Delay(160);
        report.Add("lesson-menu",Refresh(),question.IsDropDownOpen&&question.Items.Count>=100&&tail.Text=="");
        question.IsDropDownOpen=false;editor.Focus();await Task.Delay(160);
        var settings=new CloudDialog(this,extraPrompt,()=>{},_=>{});
        var dismissed=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
        dismissed.Tick+=(_,_)=>{dismissed.Stop();settings.DialogResult=false;};
        dismissed.Start();
        report.Add("settings-cancel",Refresh(),settings.ShowDialog()==false&&settings.Prompt==extraPrompt);
        editor.Focus();await Task.Delay(160);
        report.Add("return-after-settings",Refresh(),editor.IsKeyboardFocused&&IsActive);
    }
    async Task TestProtectedHints(Report report){
        // Keep unrelated floating windows out of the pixel comparisons.
        bool wasTopmost=Topmost;
        var brush=editor.CaretBrush;
        Topmost=true;
        editor.CaretBrush=Brushes.Transparent; // Exclude blink timing from the pixel test.
        try{await CheckProtectedPixels(report);}
        finally{editor.CaretBrush=brush;Topmost=wasTopmost;}
    }
    async Task CheckProtectedPixels(Report report){
        question.SelectedIndex=0;lang.SelectedIndex=0;Set("cl");
        if(!whole)ToggleWhole();
        if(on)Toggle();
        await Task.Delay(320);
        int[] Pixels(){
            if(!IsActive||!editor.IsKeyboardFocused)throw new InvalidOperationException("test input not focused");
            var origin=editor.PointToScreen(new Point(0,0));
            var a=new System.Drawing.Rectangle((int)Math.Round(origin.X),(int)Math.Round(origin.Y),500,268);
            using var bmp=CaptureGeometry.Grab(a);
            var rgb=new int[bmp.Width*bmp.Height];
            for(int y=0;y<bmp.Height;y++)for(int x=0;x<bmp.Width;x++)rgb[y*bmp.Width+x]=bmp.GetPixel(x,y).ToArgb();
            return rgb;
        }
        var baseline=Pixels();
        var cell=editor.GetRectFromCharacterIndex(editor.CaretIndex);
        var tl=editor.PointToScreen(cell.TopLeft)-editor.PointToScreen(new Point());
        var br=editor.PointToScreen(cell.BottomRight)-editor.PointToScreen(new Point());
        int OutsideCaret(int[] current)=>current.Select((c,i)=>(c,i)).Count(p=>p.c!=baseline[p.i]&&
            !(Math.Abs(p.i%500-tl.X)<4&&p.i/500>=tl.Y-2&&p.i/500<=br.Y+2));
        int body=baseline.Count(i=>i!=baseline[^1]);
        int Delta(int[] x)=>x.Zip(baseline,(a,b)=>a!=b).Count(d=>d);
        Toggle();await Task.Delay(280);
        int publicDelta=Delta(Pixels());
        protect.IsChecked=true;await Task.Delay(370);
        double Distance(){
            var cell=editor.GetRectFromCharacterIndex(editor.CaretIndex);
            return (editor.PointToScreen(cell.TopLeft)-tail.PointToScreen(new Point(0,0))).Length;
        }
        var delta=Distance();
        var protectedPixels=Pixels();
        int privateDelta=Delta(protectedPixels),privateOutside=OutsideCaret(protectedPixels);
        report.Add("private-whole",Refresh(),privateReady&&privateWindow?.IsVisible==true&&delta<=3&&
            tail.Text=="ass Solution:"&&rest.Text.Contains("def twoSum")&&idea.Text.Length>0&&privateOutside==0&&privateDelta<90&&publicDelta>150&&body>25,delta);
        Left+=11;Top+=7;await Task.Delay(300);
        var moved=Distance();
        var afterMove=Pixels();
        var movedState=Refresh();
        bool movedVisible=privateWindow?.IsVisible==true&&rest.Text.Contains("def twoSum");
        ToggleWhole();await Task.Delay(230);
        var singlePixels=Pixels();
        var singleState=Refresh();
        bool singleVisible=tail.Text=="ass Solution:"&&rest.Text==""&&editor.Text=="cl";
        // Compare against the same screen coordinates. A fixed desktop overlay
        // or different pixel rounding after the move must not count as a hint.
        Toggle();await Task.Delay(280);
        baseline=Pixels();
        Toggle();await Task.Delay(280);
        int movedDelta=Delta(afterMove),movedOutside=OutsideCaret(afterMove);
        report.Add("private-move",movedState,movedVisible&&moved<=3&&movedOutside==0&&movedDelta<90,moved);
        int lineDelta=Delta(singlePixels),lineOutside=OutsideCaret(singlePixels);
        report.Add("private-line",singleState,singleVisible&&lineOutside==0&&lineDelta<90);
        var other=new Window{Owner=this,Width=200,Height=100,Title="临时失焦测试"};
        other.Show();other.Activate();await Task.Delay(220);
        report.Add("private-blur",Refresh(),tail.Text==""&&idea.Text=="");
        other.Close();Activate();await Task.Delay(240);
        report.Add("private-restore",Refresh(),editor.IsKeyboardFocused&&tail.Text=="ass Solution:"&&Distance()<=3);
        File.WriteAllText("private.json",System.Text.Json.JsonSerializer.Serialize(new{
            body,publicDelta,privateDelta,movedDelta,lineDelta,privateOutside,movedOutside,lineOutside,delta,moved
        }));
        protect.IsChecked=false;await Task.Delay(270);
        report.Add("public-again",Refresh(),Delta(Pixels())>150&&tail.Text=="ass Solution:");
    }
    bool cloudCard,captureOnly;
    async Task TestOwnCard(Report report){
        using var sample=TestCard.Draw();
        var initial=CaptureGeometry.Png(sample);
        bool identical=false;
        using(var w=new System.Windows.Forms.Form{
            Text="固定练习题图验证",StartPosition=System.Windows.Forms.FormStartPosition.CenterScreen,
            FormBorderStyle=System.Windows.Forms.FormBorderStyle.None,ShowInTaskbar=false,TopMost=true,
            AutoScaleMode=System.Windows.Forms.AutoScaleMode.None,ClientSize=sample.Size,
            BackgroundImage=sample,BackgroundImageLayout=System.Windows.Forms.ImageLayout.None}){
            w.Show();w.Activate();w.Refresh();await Task.Delay(320);
            var bounds=w.RectangleToScreen(w.ClientRectangle);
            var pin=TargetArea.TryBind(w.Handle,bounds);
            report.Add("owned-foreground",Refresh(),pin!=null&&pin.Active());
            if(pin!=null&&pin.Active()){
                using var screen=CaptureGeometry.Grab(bounds,pin);
                var observed=CaptureGeometry.Png(screen);
                identical=initial.AsSpan().SequenceEqual(observed);
                Array.Clear(observed);
                w.Left+=22;await Task.Delay(90);
                report.Add("moved-blocked",Refresh(),!pin.Active());
            }
            report.Add("exact-crop",Refresh(),identical);
            w.Close();
        }
        Activate();editor.Focus();await Task.Delay(210);
        if(!identical)return;
        var currentCount=received.Count;
        if(!cloudCard)return;
        // Only ever transmit the locally generated, fixed card, never a desktop buffer.
        extraPrompt="严格按题图中的函数签名，仅用两行实现函数。";
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        await RequestAnswer(initial,0);
        var ms=elapsed.ElapsedMilliseconds;
        if(received.Count!=currentCount+1){
            report.Add("api-received",Refresh(),false);return;
        }
        var response=ActiveAnswer!;
        string compact=string.Concat(response.Code.Where(c=>!char.IsWhiteSpace(c)));
        bool expected=compact is "deftwice(n):returnn*2" or "deftwice(n):return2*n" or "deftwice(n):returnn+n" or "deftwice(n):returnn<<1";
        report.Add("api-content",Refresh(),expected&&response.Idea.Any(c=>c>=0x4e00&&c<=0x9fff));
        File.WriteAllText("card-report.txt",$"Qwen4-Max synthetic card 860x240, expected code: {expected}, elapsed ms: {ms}");
        if(!expected)return;
        ToggleWhole();Set("def tw");await Task.Delay(260);
        var s=Refresh();
        report.Add("api-to-tsf",s,s.phase==Phase.Match&&s.tail==tail.Text&&tail.Text.StartsWith("ice(")&&
            rest.Text.Contains("return")&&idea.Text=="# "+s.idea&&s.idea==response.Idea&&editor.Text=="def tw");
        SnapshotPractice("card-whole");
        ToggleWhole();await Task.Delay(250);
        report.Add("api-line-no-refetch",Refresh(),received.Count==currentCount+1&&rest.Text==""&&tail.Text.StartsWith("ice("));
        SnapshotPractice("card-line");
    }
    sealed class SampleThenCode:System.Net.Http.HttpMessageHandler {
        internal int Calls;
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request,System.Threading.CancellationToken token){
            var content=++Calls==1?"""[{"n":2,"expected_output":4}]""":"def twice(n):  # number\n    # double it\n    return n * 2";
            var body=System.Text.Json.JsonSerializer.Serialize(new{choices=new[]{new{finish_reason="stop",message=new{content}}}});
            return Task.FromResult(new System.Net.Http.HttpResponseMessage{Content=new System.Net.Http.StringContent(body)});
        }
    }
    sealed class FixedQuestion(byte[] original,bool online):IQuestionService {
        public bool Configured=>true;
        internal readonly SampleThenCode Stub=new();
        internal int Count;
        internal bool Exact=true;
        public async Task<Answer> Solve(byte[] png,string language,string prompt,System.Threading.CancellationToken token){
            Count++;
            Exact&=original.AsSpan().SequenceEqual(png)&&language=="python"&&prompt.Length>0;
            if(!Exact){
                using var a=new MemoryStream(original);
                using var b=new MemoryStream(png);
                using var expected=new System.Drawing.Bitmap(a);
                using var actual=new System.Drawing.Bitmap(b);
                int n=0,left=actual.Width,top=actual.Height,right=0,bottom=0;
                for(int y=0;y<Math.Min(actual.Height,expected.Height);y++)
                    for(int x=0;x<Math.Min(actual.Width,expected.Width);x++)
                        if(actual.GetPixel(x,y)!=expected.GetPixel(x,y)){
                            n++;left=Math.Min(x,left);right=Math.Max(x,right);top=Math.Min(y,top);bottom=Math.Max(y,bottom);
                        }
                File.WriteAllText("pixel-check.txt",$"matches {original.AsSpan().SequenceEqual(png)}, python {language=="python"}, prompt {prompt.Length>0}, size {actual.Size} differences {n} bounds {left},{top} to {right},{bottom}");
            }
            if(online){
                if(!Exact||Count!=1)throw new AnswerError("测试选区不匹配，已取消。");
                // Even in the explicit cloud test, only transmit the generated fixture.
                return await new BeijingService().Solve(original,language,prompt,token);
            }
            using var http=new System.Net.Http.HttpClient(Stub);
            return await Qwen.SolveAsync(http,"fixture",png,language,prompt,token);
        }
    }
    async Task TestSessionHotkey(Report report){
        using var card=TestCard.Draw();
        using var w=new System.Windows.Forms.Form{
            Text="测试专用题卡",StartPosition=System.Windows.Forms.FormStartPosition.CenterScreen,
            FormBorderStyle=System.Windows.Forms.FormBorderStyle.None,ShowInTaskbar=false,
            AutoScaleMode=System.Windows.Forms.AutoScaleMode.None,ClientSize=card.Size,
            BackgroundImage=card,BackgroundImageLayout=System.Windows.Forms.ImageLayout.None};
        var pointer=System.Windows.Forms.Cursor.Position;
        var screen=System.Windows.Forms.Screen.FromPoint(pointer).WorkingArea;
        w.StartPosition=System.Windows.Forms.FormStartPosition.Manual;
        // Avoid overlapping mouse highlights during pixel comparisons.
        int inset=Math.Max(0,(screen.Height-2*card.Height)/4);
        int y=pointer.Y<screen.Top+screen.Height/2?screen.Bottom-card.Height-inset:screen.Top+inset;
        w.Location=new System.Drawing.Point(screen.Left+36,y);
        var previous=service;
        var fixedQuestion=new FixedQuestion(CaptureGeometry.Png(card),captureOnly&&cloudCard);
        service=fixedQuestion;
        using var drive=new System.Windows.Forms.Timer{Interval=135};
        try{
            protect.IsChecked=true;
            w.Show();w.Activate();w.Refresh();await Task.Delay(350);
            var region=w.RectangleToScreen(w.ClientRectangle);
            // Avoid a floating window covering part of the test card. Move
            // only our own fixture, never an unrelated desktop window.
            foreach(int x in new[]{screen.Left,screen.Right-card.Width,screen.Left+(screen.Width-card.Width)/2}){
                if(TargetArea.TryBind(w.Handle,region)!=null)break;
                w.Left=x;w.Refresh();await Task.Delay(90);
                region=w.RectangleToScreen(w.ClientRectangle);
            }
            int count=received.Count;
            bool cancel=true,safe=false,preview=false;
            bool arrow=false,beam=false,drag=false;
            var arrowCursor=System.Windows.Forms.Cursors.Arrow;
            var textCursor=System.Windows.Forms.Cursors.IBeam;
            async Task FromPointer(System.Windows.Forms.Cursor expected){
                // Put the fixture itself under the pointer without moving the mouse.
                // Restore its position before the selection is captured.
                var pos=System.Windows.Forms.Cursor.Position;
                w.Cursor=expected;
                // Keep the fixture on the same DPI even near a monitor boundary.
                var bounds=System.Windows.Forms.Screen.FromPoint(pos).Bounds;
                w.Location=new System.Drawing.Point(
                    Math.Clamp(pos.X-card.Width/2,bounds.Left,Math.Max(bounds.Left,bounds.Right-card.Width)),
                    Math.Clamp(pos.Y-card.Height/2,bounds.Top,Math.Max(bounds.Top,bounds.Bottom-card.Height)));
                w.Activate();w.Refresh();await Task.Delay(180);
                System.Windows.Forms.Cursor.Current=expected;
                bool original=RegionPicker.PointerHandle()==expected.Handle;
                var pending=CaptureQuestion(true);
                w.Location=region.Location;
                w.Refresh();DwmFlush();
                await pending;
                report.Add(cancel?"source-arrow":"source-ibeam",Refresh(),original);
            }
            int ticks=0;
            drive.Tick+=(_,_)=>{
                var modal=Application.Current.Windows.OfType<CloudDialog>().FirstOrDefault(d=>d.IsVisible);
                if(modal!=null){preview=true;modal.DialogResult=false;return;}
                var picker=System.Windows.Forms.Application.OpenForms.OfType<RegionPicker>().FirstOrDefault();
                if(picker==null||!picker.Visible)return;
                bool SamePointer(System.Windows.Forms.Cursor expected)=>
                    picker.Cursor.Handle==expected.Handle&&RegionPicker.PointerHandle()==expected.Handle;
                if(cancel){
                    arrow=SamePointer(arrowCursor);
                    picker.CancelSelection();return;
                }
                if(!picker.Bounds.Contains(region)){picker.CancelSelection();return;}
                if(++ticks==1){
                    beam=SamePointer(textCursor);
                    picker.BeginSelection(region.Location);return;
                }
                drag=picker.Capture&&SamePointer(textCursor);
                safe=picker.Protected&&!picker.ShowInTaskbar;
                picker.FinishSelection(new System.Drawing.Point(region.Right,region.Bottom));
            };
            drive.Start();
            await FromPointer(arrowCursor);
            report.Add("picker-original-arrow",Refresh(),arrow);
            report.Add("cancel-no-upload",Refresh(),fixedQuestion.Count==0&&received.Count==count);
            cancel=false;
            w.Activate();w.Refresh();await Task.Delay(350);
            await FromPointer(textCursor);
            drive.Stop();
            await Task.Delay(240);
            report.Add("picker-protected",Refresh(),safe);
            report.Add("picker-original-ibeam",Refresh(),beam);
            report.Add("picker-original-during-drag",Refresh(),drag);
            report.Add("exact-auto-send-once",Refresh(),!preview&&fixedQuestion.Count==1&&fixedQuestion.Exact);
            if(preview||fixedQuestion.Count!=1)File.AppendAllText("pixel-check.txt",$" preview={preview} count={fixedQuestion.Count}");
            report.Add("no-focus-steal",Refresh(),!IsActive&&WindowState==WindowState.Minimized&&TargetArea.GetForegroundWindow()==w.Handle);
            var compact=string.Concat(Code.Where(c=>!char.IsWhiteSpace(c)));
            bool expected=compact is "deftwice(n):returnn*2" or "deftwice(n):return2*n" or "deftwice(n):returnn+n" or "deftwice(n):returnn<<1";
            report.Add("auto-load-answer",Refresh(),received.Count==count+1&&expected&&ActiveAnswer?.Idea.Any(c=>c>=0x4e00&&c<=0x9fff)==true);
            if(!cloudCard)report.Add("auto-recover-examples",Refresh(),fixedQuestion.Stub.Calls==2&&expected);
            report.Add("auto-follow-answer",Refresh(),expected&&FollowMatch.Find(Code,"def tw",false)?.Text=="ice(n):");
            if(!cloudCard&&expected){
                report.Add("captured-comments-kept",Refresh(),received[^1].Solution.Code.Contains("# double it")&&!Code.Contains('#'));
                foreach(string input in new[]{"def twice(n):\n","def twice(n):  # number\n    # double it\n"}){
                    var hint=FollowMatch.Find(Code,input+"    r",false,true);
                    report.Add(input.Contains('#')?"follow-typed-comment":"follow-skipped-comment",Refresh(),hint?.Text=="eturn n * 2");
                }
            }
            if(!expected)File.WriteAllText("capture-status.txt",cloudNote.Text);
        }finally{
            drive.Stop();w.Close();service=previous;
        }
    }
    async Task TestCapture(Report report) {
        report.Add("no-global-keys-while-off",Refresh(),!globalKeys.Active);
        var monitor=System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
        using(var pick=new RegionPicker(monitor)){
            pick.Shown+=(_,_)=>pick.BeginInvoke(new Action(()=>{
                pick.BeginSelection(new System.Drawing.Point(monitor.Left+510,monitor.Top+310));
                pick.FinishSelection(new System.Drawing.Point(monitor.Left+50,monitor.Top+70));
            }));
            bool accepted=pick.ShowDialog()==System.Windows.Forms.DialogResult.OK;
            report.Add("picker-rect",Refresh(),accepted&&pick.Selected==new System.Drawing.Rectangle(monitor.Left+50,monitor.Top+70,460,240));
        }
        using(var cancelled=new RegionPicker(monitor)){
            cancelled.Shown+=(_,_)=>cancelled.BeginInvoke(new Action(cancelled.CancelSelection));
            report.Add("picker-cancel",Refresh(),cancelled.ShowDialog()==System.Windows.Forms.DialogResult.Cancel&&cancelled.Selected.IsEmpty);
        }
        var before=editor.Text;
        Activate();editor.Focus();await Task.Delay(200);
        report.Add("input-after-picker",Refresh(),editor.IsKeyboardFocused&&editor.Text==before);
        await TestOwnCard(report);
    }
    void SnapshotPractice(string name){
        UpdateLayout();
        var area=(FrameworkElement)Content;
        var margin=area.Margin;
        var frame=new Size(area.ActualWidth+margin.Left+margin.Right,area.ActualHeight+margin.Top+margin.Bottom);
        var bmp=new RenderTargetBitmap((int)Math.Ceiling(frame.Width),(int)Math.Ceiling(frame.Height),96,96,PixelFormats.Pbgra32);
        var visual=new DrawingVisual();
        using(var draw=visual.RenderOpen()){
            draw.DrawRectangle(Background,null,new Rect(0,0,bmp.PixelWidth,bmp.PixelHeight));
            draw.DrawRectangle(new VisualBrush(area){Stretch=Stretch.Fill},null,new Rect(margin.Left,margin.Top,area.ActualWidth,area.ActualHeight));
        }
        bmp.Render(visual);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var output=File.Create(name+".png");encoder.Save(output);
    }
    async Task TestAnswers(Report report){
        async Task AssertView(string name,string typed,string tailText,string restText,string tip,bool visual=false){
            await Task.Delay(230);
            var sample=Refresh();
            UpdateLayout();
            var pos=editor.GetRectFromCharacterIndex(editor.CaretIndex);
            var start=editor.GetRectFromCharacterIndex(editor.GetCharacterIndexFromLineIndex(editor.LineCount-1));
            double x=System.Windows.Controls.Canvas.GetLeft(tail),y=System.Windows.Controls.Canvas.GetTop(tail);
            double rx=System.Windows.Controls.Canvas.GetLeft(rest),ry=System.Windows.Controls.Canvas.GetTop(rest);
            double iy=System.Windows.Controls.Canvas.GetTop(idea);
            bool align=Math.Abs(x-pos.X)<=2&&Math.Abs(y-pos.Y)<=2&&
                (restText==""?iy>y:Math.Abs(rx-start.Left)<=2&&Math.Abs(ry-pos.Bottom)<=2&&iy>=ry+rest.ActualHeight-1);
            bool pass=sample.phase==Phase.Match&&sample.tail==tailText&&tail.Text==tailText&&
                rest.Text==IndentGuide.Mark(restText)&&idea.Text==tip&&sample.idea==tip[2..]&&editor.IsKeyboardFocused&&
                editor.Text==typed&&align&&rest.Background==null&&!layer.IsHitTestVisible;
            report.Add(name,sample,pass,Math.Round((pos.TopLeft-new Point(x,y)).Length,2));
            if(visual)SnapshotPractice(name);
        }
        LoadSample();
        var prior=editor.Text;
        ToggleWhole();
        await AssertView("whole-local",prior,"rget - num",
            string.Join('\n',bank[0].code["python"].Split('\n').Skip(5)),"# "+bank[0].steps[4],true);
        var answer=new Answer("def twice(n):\n    # double it\n    return n * 2","将输入乘以二。");
        AcceptAnswer(answer,0);
        await AssertView("whole-new","",answer.Code.Split('\n')[0],"    return n * 2","# 将输入乘以二。");
        Set("def tw");
        await AssertView("whole-prefix","def tw","ice(n):","    return n * 2","# 将输入乘以二。",true);
        ToggleWhole();
        await AssertView("single-prefix","def tw","ice(n):","","# 将输入乘以二。",true);
        ToggleWhole();Set("def twice(n):");
        await AssertView("whole-boundary","def twice(n):","","    return n * 2","# 将输入乘以二。");
        Set("def twice(n):\r\n    ret");
        await AssertView("whole-next","def twice(n):\r\n    ret","urn n * 2","","# 将输入乘以二。");
        Set("def twice(n):\r\n    # double it\r\n    ret");
        await AssertView("whole-next-comment","def twice(n):\r\n    # double it\r\n    ret","urn n * 2","","# 将输入乘以二。");
        Set("def twice(n):\r\n  ");await Task.Delay(230);
        report.Add("visible-spaces",Refresh(),tail.Text=="··return n * 2"&&indentHint.Text=="本行 4 格，还差 2 格"&&
            editor.Text=="def twice(n):\r\n  "&&Code=="def twice(n):\n    return n * 2");
        Set("def twice(n):\r\n        ");await Task.Delay(230);
        report.Add("over-indent",Refresh(),tail.Text=="return n * 2"&&indentHint.Text=="本行 4 格，退 4 格");
        Set("def twiX");await Task.Delay(200);
        report.Add("custom-wrong",Refresh(),rest.Text==""&&tail.Text==""&&idea.Text==""&&indentHint.Text==""&&editor.Text=="def twiX");
        Set("def tw");editor.Select(2,2);await Task.Delay(180);
        report.Add("custom-selected",Refresh(),rest.Text==""&&tail.Text=="");
        Set("def tw");Toggle();await Task.Delay(180);
        report.Add("custom-off",Refresh(),rest.Text==""&&tail.Text==""&&idea.Text=="");
        Toggle();await AssertView("custom-on","def tw","ice(n):","    return n * 2","# 将输入乘以二。");
        int customIndex=question.SelectedIndex;
        question.SelectedIndex=0;
        await Task.Delay(220);
        report.Add("bank-draft-kept",Refresh(),editor.Text==prior&&tail.Text=="rget - num");
        question.SelectedIndex=customIndex;
        await AssertView("answer-draft-kept","def tw","ice(n):","    return n * 2","# 将输入乘以二。");
        var many=string.Join("\n",Enumerable.Repeat("    answer = answer + 1",126))+"\n    return answer";
        AcceptAnswer(new Answer("def count(answer):\n"+many,"重复累加。"),0);
        await Task.Delay(260);
        Refresh();UpdateLayout();
        report.Add("long-answer-scroll",Refresh(),rest.Text==IndentGuide.Mark(many)&&scroll.ScrollableHeight>1200&&editor.Text.Length==0);
        Set("def count(answer):\r\n"+string.Join("\r\n",Enumerable.Repeat("    answer = answer + 1",126))+"\r\n    ret");
        await Task.Delay(420);
        report.Add("long-input-tsf",Refresh(),Refresh().phase==Phase.Match&&tail.Text=="urn answer"&&editor.Text.Length>2304);
        question.SelectedIndex=0;ToggleWhole();
        await Task.Delay(200);
        report.Add("mode-no-change",Refresh(),rest.Text==""&&tail.Text=="rget - num"&&editor.Text==prior);
    }
}
