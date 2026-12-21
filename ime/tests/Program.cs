using System.Net;
using System.Text.Json;
using System.Drawing.Imaging;

static class Checks {
    static int count;
    static void Check(bool ok,string name){
        if(!ok)throw new InvalidOperationException("FAIL "+name);
        Console.WriteLine("PASS "+name); count++;
    }
    static async Task Reject(Func<Task> run,string name){
        try{await run();}catch(AnswerError e){
            Check(!e.Message.Contains("PRIVATE")&&!e.Message.Contains("sk-"),name);
            return;
        }
        throw new Exception("Expected rejection "+name);
    }
    static string Envelope(string text,string finish="stop")=>JsonSerializer.Serialize(new{
        choices=new[]{new {message=new{content=text,reasoning_content="PRIVATE ignored"},finish_reason=finish}}});
    static readonly string Valid=Envelope(JsonSerializer.Serialize(new{code="def test():\r\n\treturn 42\n",idea="返回答案。"}));
    static readonly string Language="python";
    sealed class Reply(string body,HttpStatusCode status=HttpStatusCode.OK,string? fallback=null):HttpMessageHandler {
        public int Hits;
        public Uri? Target;
        public string? Payload,Auth;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
            Hits++;
            Target=req.RequestUri;
            Auth=req.Headers.Authorization?.ToString();
            Payload=await req.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status){Content=new StringContent(Hits>1&&fallback!=null?fallback:body)};
        }
    }
    // A self-contained, deterministic practice card. No desktop / clipboard / files.
    public static byte[] Card(){
        using var bmp=TestCard.Draw();
        using var stream=new MemoryStream();
        bmp.Save(stream,ImageFormat.Png);return stream.ToArray();
    }
    static void HistoryChecks(Answer answer){
        string path=Path.Combine(Path.GetTempPath(),"practice-history-"+Guid.NewGuid().ToString("N"));
        try{
            var store=new AnswerHistory(path);
            Check(!store.Whole&&store.Read(out int errors).Count==0&&errors==0,"empty library");
            var item=SavedAnswer.Create(0,answer);
            var second=SavedAnswer.Create(1,new Answer("return 42;","返回结果。"));
            Check(store.Save(item)&&store.Save(second),"save two captures independently");
            var file=Path.Combine(path,item.Id.ToString("N")+".dpapi");
            Check(!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains("def test"),"encrypted on disk");
            item=item with {Title="复习 / 返回值",Draft="def tes"};
            Check(store.Save(item)&&item.Progress=="练习中","rename and keep partial draft");
            var restored=new AnswerHistory(path).Read(out errors);
            Check(errors==0&&restored.Count==2&&restored.Contains(item)&&restored.Contains(second),"restore code, idea, language, title and draft");
            item=item with {Draft=answer.Code.Replace("\n","\r\n")};
            Check(store.Save(item)&&item.Progress=="已完成"&&new AnswerHistory(path).Read(out errors).Contains(item),"completed text remains after restart");
            Check(!store.Save(item with {Title="  "})&&!store.Save(item with {Language=9}),"reject invalid updates");
            File.WriteAllText(Path.Combine(path,"broken.dpapi"),"invalid");
            Check(store.Read(out errors).Count==2&&errors==1,"isolate bad records");
            Check(store.SetWhole(true)&&new AnswerHistory(path).Whole&&store.SetWhole(false)&&!new AnswerHistory(path).Whole,"remember and reset F9 mode");
            Check(!new AnswerHistory(file).Save(item),"report unwritable destination");
            var promptPath=Path.Combine(path,"settings","prompt.dpapi");
            Check(AnswerPrompt.Load(promptPath)==Qwen.DefaultPrompt,"default capture prompt");
            AnswerPrompt.Save(promptPath,"LOCAL-ONLY-TEST");
            Check(AnswerPrompt.Load(promptPath)=="LOCAL-ONLY-TEST"&&
                !System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(promptPath)).Contains("LOCAL-ONLY-TEST"),"encrypted prompt survives restart");
            AnswerPrompt.Save(promptPath,"新的格式\n保留缩进");
            Check(AnswerPrompt.Load(promptPath)=="新的格式\n保留缩进","replace multiline prompt");
        }finally{
            if(Directory.Exists(path))Directory.Delete(path,true);
        }
    }
    static void CommentChecks(){
        const string original="# title\ndef f():  # header\n    # one\n    # two\n    return '#ok'  # result";
        const string code="def f():\n    return '#ok'";
        var item=SavedAnswer.Create(0,new Answer(original,"返回字符串。"));
        Check(item.PracticeSolution.Code==code&&item.Solution.Code==original,"Python comments optional without changing saved code");
        Check(Preview.For(item.PracticeSolution.Code,"",true,true) is {Tail:"def f():",More:"    return '#ok'"},"skip leading and consecutive comments");
        foreach(var prefix in new[]{"def f():\n","# title\r\ndef f():  # header\r\n\t# one\r\n","def f():\r    # two\r"}){
            Check(Preview.Prefix(prefix,true)=="def f():\n","indentation reference skips optional comment");
            Check(Preview.For(code,prefix+"\tr",false,true)?.Tail=="eturn '#ok'","practice accepts comment or omission");
            Check(FollowMatch.Find(code,prefix,true,true)?.Text=="    return '#ok'","caret shows next code after Enter");
            Check(FollowMatch.Find(code,prefix+"    r",false,true)?.Text=="eturn '#ok'","caret keeps first character after comment");
            Check((item with {Draft=prefix+"    return '#ok'"}).Progress=="已完成","optional comment completion");
        }
        Check((item with {Draft=original}).Progress=="已完成"&&(item with {Draft=code}).Completed,"full and abbreviated answers complete");
        Check(Preview.For(code,"def f():\n    # partial",false,true)==null,"do not place executable text inside a comment");
        Check(Preview.For(code,"def g(): # changed\n",false,true)==null,"wrong code still rejected before comment");
        Check(Preview.For(code,"def f():\n    return '#x",false,true)==null,"hash inside a string remains required");
        string literals="x = \"a\\\"#b\"\ny = '''\n# literal\n'''";
        Check(Preview.Prefix(literals+"  # end",true)==literals,"quoted, escaped and multiline hashes preserved");
        var cpp=SavedAnswer.Create(2,new Answer("#include <vector>\nint test() { return 1; }","test"));
        Check(cpp.PracticeSolution==cpp.Solution&&Preview.Prefix("#include",false)=="#include","preprocessor directives untouched");
    }
    static void IndentChecks(){
        const string first="def f():\n    if a:\n        if b:\n";
        const string code=first+"            return 'a b'\n    return 0";
        var nested=Preview.For(code,first+"\t\t",true,true)!;
        Check(nested.Guide.Label=="本行 12 格，还差 4 格    下一行 4 格（退 8 格）"&&nested.Guide.Pending==4,
            "nested indent and two-level dedent");
        Check(IndentGuide.Mark(nested.Tail,nested.Guide.Pending)=="····return 'a b'"&&
            IndentGuide.Mark(nested.More)=="····return 0","mark only pending spaces");
        var projected=FollowMatch.Find(code,first+"        ",true,true)!;
        Check(projected.Guide==nested.Guide&&IndentGuide.Mark(projected.Text,projected.Guide!.Pending)=="····return 'a b'\n····return 0",
            "caret and practice indent match");
        var partial=Preview.For(code,first+"            return",false,true)!;
        Check(IndentGuide.Mark(partial.Tail,partial.Guide.Pending)==" 'a b'"&&partial.Guide.Label.Contains("退 8 格"),
            "do not dot an expression space");
        var last=first+"            return 'a b'\n";
        foreach(var prefix in new[]{"            ","\t\t\t"}){
            var over=Preview.For(code,last+prefix,false,true)!;
            Check(over.Guide.Correction&&over.Guide.Label=="本行 4 格，退 8 格"&&over.Tail=="return 0"&&
                FollowMatch.Find(code,last+prefix,false,true)?.Guide==over.Guide,"auto indent overrun");
        }
        Check(FollowMatch.Find(code,last+"  r",false,true)?.Guide?.Label=="本行 4 格，行首少 2 格","under-indented typed line");
        var wrong=SavedAnswer.Create(0,new Answer(code,"test")) with {Draft=last+"        return 0"};
        Check(Preview.For(code,last+"    x",false,true)==null&&!wrong.Completed,
            "wrong body still pauses and a wrong indent never completes the exercise");
        Check(Preview.For("if a:\n    pass\nx = 1","if a:\n    pass",false,true)?.Guide.Label.Contains("下一行 0 格（退 4 格）")==true,
            "dedent to first column");
        Check(Preview.For("a\n\n    b","a",false)?.Guide.Label.EndsWith("下一行空行")==true,"blank line announcement");
    }
    static async Task Offline(){
        IndentChecks();
        CommentChecks();
        var png=Card();
        var fake=new Reply(Valid);
        using var http=new HttpClient(fake);
        var result=await Qwen.SolveAsync(http,"sk-TEST-FIXTURE-PRIVATE",png,Language,"只写函数",default);
        Check(result.Code=="def test():\n    return 42"&&result.Idea=="返回答案。","normalize CRLF and indentation");
        HistoryChecks(result);
        string fences=new string((char)96,3);
        var solution=JsonSerializer.Serialize(new{code=result.Code,idea=result.Idea});
        var single="["+"\n  "+solution+"\n]";
        Check(Qwen.Parse(Envelope(single))==result,"single answer array retains code and idea");
        var alternatives=new[]{
            new{solution_id="java",language="Java",code="class Solution {}"},
            new{solution_id="empty",language="Python3",code=""},
            new{solution_id="python3_dfs",language="Python3",code=result.Code},
            new{solution_id="python3_bfs",language="Python3",code="def other():\n    return 1"}};
        Check(Qwen.Parse(Envelope(JsonSerializer.Serialize(alternatives)),Language)==new Answer(result.Code,Qwen.MissingIdea),
            "prefer first valid solution in requested language");
        Check(Qwen.Parse(JsonSerializer.Serialize(new{choices=new[]{new{finish_reason="stop",message=new{content=alternatives}}}}),Language).Code==result.Code,
            "direct content with multiple algorithms");
        Check(Qwen.Parse(Envelope(JsonSerializer.Serialize(new{solutions=alternatives})),Language).Code==result.Code,"nested solutions");
        try{Qwen.Parse(Envelope(JsonSerializer.Serialize(alternatives)),"go");throw new Exception("Wrong language selected");}
        catch(AnswerError e){Check(e.NeedsSolution,"never silently switch languages");}
        Check(Qwen.Parse(Envelope($"{fences}json\n{single}\n{fences}"))==result,"single answer array in markdown");
        Check(Qwen.Parse(Envelope(JsonSerializer.Serialize(single)))==result,"double encoded answer array");
        foreach(var ambiguous in new[]{"[]","["+solution+","+solution+"]"}){
            try{Qwen.Parse(Envelope(ambiguous));throw new Exception("Accepted ambiguous answer list");}
            catch(AnswerError e){Check(e.NeedsSolution,"empty or multiple answers require a solution");}
        }
        Check(Qwen.Parse(Envelope($"答复\n{fences}json\n{solution}\n{fences}"))==result,"JSON in markdown");
        Check(Qwen.Parse(Envelope($"结果为 {solution}。"))==result,"prose around object");
        Check(Qwen.Parse(Envelope(JsonSerializer.Serialize(solution)))==result,"double encoded result");
        Check(Qwen.Parse(Envelope(JsonSerializer.Serialize(new{code=result.Code})))==new Answer(result.Code,Qwen.MissingIdea),"missing idea retains code");
        Check(Qwen.Parse(Envelope(JsonSerializer.Serialize(new{Code=result.Code,Explanation=result.Idea})))==result,"case insensitive fields");
        Check(Qwen.Parse(Envelope(JsonSerializer.Serialize(new{代码=result.Code.Split('\n'),思路=result.Idea})))==result,"line array and Chinese fields");
        Check(Qwen.Parse(Envelope($"{fences}python\n{result.Code}\n{fences}"))==new Answer(result.Code,Qwen.MissingIdea),"standalone code block");
        Check(Qwen.Parse(Envelope(result.Code))==new Answer(result.Code,Qwen.MissingIdea),"plain Python function");
        Check(Qwen.Parse(Envelope(solution.Replace("\\n","\n")))==result,"unescaped newline in JSON string");
        Check(Qwen.Parse(JsonSerializer.Serialize(new{choices=new[]{new{finish_reason="stop",message=new{content=resultObject()}}}}))==result,"object content");
        object resultObject()=>new{code=result.Code,idea=result.Idea};
        Check(Qwen.Parse(JsonSerializer.Serialize(new{choices=new[]{new{finish_reason="stop",message=new{content=new[]{resultObject()}}}}}))==result,
            "direct array of answer objects");
        Check(Qwen.Parse(Envelope(JsonSerializer.Serialize(new{result=new{solution=resultObject()}})))==result,"nested solution");
        Check(Qwen.Parse(Envelope(JsonSerializer.Serialize(new{code=solution})))==result,"embedded JSON in code field");
        Check(Qwen.Parse(Envelope(single.Replace("\\n","\n")))==result,"unescaped newlines in answer array");
        Check(Qwen.Parse(Envelope(JsonSerializer.Serialize(new{code="def test():\\n    return 42",idea=result.Idea})))==result,"double escaped indentation");
        var literal="def test():\n    return '\\n    '";
        Check(Qwen.Parse(Envelope(JsonSerializer.Serialize(new{code=literal}))).Code==literal,"literal escape in source stays unchanged");
        var segments=new[]{new{type="reasoning",text="PRIVATE"},new{type="text",text=solution}};
        Check(Qwen.Parse(JsonSerializer.Serialize(new{output=new{choices=new[]{new{finish_reason="stop",message=new{content=segments}}}}}))==result,
            "text segments exclude reasoning");
        try{Qwen.Parse(Envelope("unstructured response"));throw new Exception("Missing validation");}
        catch(AnswerError e){Check(e.NeedsSolution&&!e.Message.Contains("unstructured"),"ambiguous response requests code without leaking text");}
        try{Qwen.Parse(Envelope(solution,"length"));throw new Exception("Accepted partial answer");}
        catch(AnswerError e){Check(!e.NeedsSolution&&e.Message.Contains("截断"),"do not recover truncated answers");}
        try{Qwen.Parse(Envelope(""));throw new Exception("Accepted empty content");}
        catch(AnswerError e){Check(e.NeedsSolution&&e.Message.Contains("正文"),"empty body error separate from format error");}
        Check(fake.Target?.ToString()=="https://cn-beijing.maas.qianwenaiapi.com/compatible-mode/v1/chat/completions"&&
              fake.Auth=="Bearer sk-TEST-FIXTURE-PRIVATE"&&fake.Hits==1,"single request to Beijing");
        using var payload=JsonDocument.Parse(fake.Payload!);
        var body=payload.RootElement;
        var content=body.GetProperty("messages")[1].GetProperty("content");
        Check(body.GetProperty("model").GetString()=="qwen4-max"&&!body.GetProperty("enable_thinking").GetBoolean()&&
              !body.GetProperty("stream").GetBoolean()&&!fake.Payload!.Contains("PRIVATE"),"model, stateless text output, no secret in body");
        Check(content[0].GetProperty("image_url").GetProperty("url").GetString()=="data:image/png;base64,"+Convert.ToBase64String(png)&&
              content[1].GetProperty("text").GetString()!.Contains("只写函数"),"exact PNG and user prompt");
        var examples=Envelope("""[{"graph":[[1],[]],"expected_output":[0,1]},{"graph":[[0]],"expected_output":[]}]""");
        var recovered=new Reply(examples,fallback:Envelope($"{fences}python\n{result.Code}\n{fences}"));
        using(var retry=new HttpClient(recovered)){
            var answer=await Qwen.SolveAsync(retry,"sk-test",png,Language,"只写函数",default);
            Check(answer.Code==result.Code&&recovered.Hits==2,"examples trigger one automatic solution request");
            using var second=JsonDocument.Parse(recovered.Payload!);
            var parts=second.RootElement.GetProperty("messages")[1].GetProperty("content");
            Check(parts[0].GetRawText()==content[0].GetRawText()&&parts[1].GetProperty("text").GetString()!.Contains("只写函数")&&
                parts[1].GetProperty("text").GetString()!.Contains("Python 3")&&!recovered.Payload!.Contains("PRIVATE")&&
                !recovered.Payload.Contains("expected_output")&&second.RootElement.GetProperty("response_format").GetProperty("type").GetString()=="text",
                "retry reuses selection, language and preference only");
        }
        foreach(var (reply,hits) in new[]{(examples,2),(Envelope("NO_SOLUTION"),2),(Envelope("""{"code":"[1,2]"}"""),2),
            (Envelope("", "content_filter"),1),(Envelope(solution,"length"),1),(Envelope($"{fences}java\nclass Solution {{}}\n{fences}"),2)}){
            var stub=new Reply(reply);
            using var retry=new HttpClient(stub);
            await Reject(()=>Qwen.SolveAsync(retry,"sk-test",png,Language,"",default),"unusable solution");
            Check(stub.Hits==hits,"bounded attempts");
        }
        var imported="from collections import deque\n\n"+result.Code;
        Check(Qwen.Parse(Envelope(imported),Language).Code==imported,"plain Python with imports");
        var mixed=$"{fences}json\n[1,2]\n{fences}\n{fences}python\n{imported}\n{fences}";
        Check(Qwen.Parse(Envelope(mixed),Language).Code==imported,"skip fenced test data before code");
        foreach(var (lang,code) in new[]{("cpp","class Solution { public: int test() {return 42;} };"),
            ("java","class Solution { public int test() {return 42;} }"),("go","func test() int { return 42 }"),
            ("csharp","public class Solution { public int Test() => 42; }")})
            Check(Qwen.Parse(Envelope(JsonSerializer.Serialize(new{code})),lang).Code==code,"accept "+lang+" solution");
        var shortIdea=Qwen.Parse(Envelope(JsonSerializer.Serialize(new{code=result.Code,idea=new string('a',173)+"😀答案"})),Language);
        Check(shortIdea.Code==result.Code&&shortIdea.Idea.Length<=175&&shortIdea.Idea.EndsWith("…")&&
            !shortIdea.Idea.Any(char.IsSurrogate),"long idea never drops good code or splits a character");
        var one=Preview.For(result.Code,"def t",false);
        var all=Preview.For(result.Code,"def t",true);
        Check(one is {Tail:"est():",More:"",Line:0},"line mode shows typed suffix only");
        Check(all is {Tail:"est():",More:"    return 42",Line:0},"whole answer realigns indentation");
        Check(Preview.For(result.Code,"def test():\r\n\tr",true) is {Tail:"eturn 42",More:"",Line:1},"typing reduces remainder");
        Check(Preview.For(result.Code,"def test():",true) is {Tail:"",More:"    return 42"},"newline boundary preserves next row");
        Check(Preview.For(result.Code,result.Code,false)==null && Preview.For(result.Code,"different",true)==null,"hide on completion and mismatch");
        Check(Preview.For("a\n\nc","a",true) is {More:"\nc"},"blank line stays in place");
        const string followCode="class Solution:\n    def twice(n):\n        return n * 2";
        Check(FollowMatch.Find(followCode,"",false) is {Row:0,Text:"class Solution:"},"follow empty editor");
        Check(FollowMatch.Find(followCode,"cl",true) is {Row:0,Text:"ass Solution:\n    def twice(n):\n        return n * 2"},"follow multi-line");
        Check(FollowMatch.Find(followCode,"class Solution:",false) is {Row:0,Text:"↵"},"follow newline marker");
        Check(FollowMatch.Find(followCode,"// preamble\r\nclass Solution:\r\n\tdef t",false) is {Row:1,Text:"wice(n):"},"follow after existing lines");
        Check(FollowMatch.Find(followCode,"class Solution:\n    def twice(n):\n  ret",false) is {Row:2,Text:"urn n * 2"},"follow editor indentation");
        Check(FollowMatch.Find(followCode,followCode,true)==null&&FollowMatch.Find(followCode,"xyz",true)==null,"follow pauses on completion or mismatch");
        Check(FollowMatch.Find(followCode,new string('a',FollowMatch.Limit+1),false)==null,"follow input window bounded");
        Check(FollowMatch.Find("first\nprint(1)\nprint(2)","pri",false)==null,"follow ambiguous line suppressed");
        Check(FollowMatch.Find(followCode,"// 已有文字\ncl",false)?.Text=="ass Solution:","match first row inside an existing file");
        Check(FollowMatch.Find(followCode,"class Solution:\n",false)?.Text=="    def twice(n):","match next row before indentation");
        Check(FollowMatch.Find(followCode,"class Sol",false)?.Text=="ution:","follow resumes after deletion");
        Check(FollowMatch.Find(followCode,"class Solution:\r\n\u00a0\u00a0def t",false)?.Text=="wice(n):","rich text nonbreaking indentation");
        foreach(var (raw,label) in new[]{
            ("PRIVATE broken","invalid JSON"),(Envelope("PRIVATE non JSON"),"bad content"),
            (Envelope("{\"code\":\"x\",\"idea\":\"y\"}","length"),"truncated"),
            (Envelope("{\"code\":\"\",\"idea\":\"看不清\"}"),"empty code"),
            (Envelope("{\"code\":\"abc\\u0000z\",\"idea\":\"idea\"}"),"NUL"),
            (Envelope("{\"code\":\"abc\\u202ez\",\"idea\":\"idea\"}"),"hidden bidi"),
            (Envelope(JsonSerializer.Serialize(new{code=new string('x',225),idea="x"})),"line limit"),
            (Envelope(JsonSerializer.Serialize(new{code=string.Concat(Enumerable.Repeat("x\n",240)),idea="x"})),"row limit")}){
            await Reject(()=>Task.FromResult(Qwen.Parse(raw)),label);
        }
        foreach(var status in new[]{401,403,429,500,302}){
            var r=new Reply("PRIVATE",(HttpStatusCode)status);
            using var c=new HttpClient(r);
            await Reject(()=>Qwen.SolveAsync(c,"sk-test",png,Language,"",default),"HTTP "+status);
            Check(r.Hits==1,"no retries "+status);
        }
        await Reject(()=>Qwen.SolveAsync(http,"",png,Language,"",default),"missing key");
        await Reject(()=>Qwen.SolveAsync(http,"sk-test",Array.Empty<byte>(),Language,"",default),"missing image");
        await Reject(()=>Qwen.SolveAsync(http,"sk-test",png,"foo","",default),"unknown language");
        Check(fake.Hits==1,"invalid input makes no requests");
        using var cancel=new CancellationTokenSource();cancel.Cancel();
        try{await Qwen.SolveAsync(http,"sk-test",png,Language,"",cancel.Token);throw new Exception("Cancellation ignored");}
        catch(OperationCanceledException){Check(fake.Hits==1,"cancelled before network");}
        using(var feed=new AnswerSession()){
            var path=@"Local\CodePractice.Live3."+feed.Id;
            Check(feed.Id.Length==32&&feed.Id.All(Uri.IsHexDigit),"unguessable session ID");
            feed.Publish(0,0,result,true,true);
            using var mm=System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting(path,System.IO.MemoryMappedFiles.MemoryMappedFileRights.Read);
            using var read=mm.CreateViewAccessor(0,0,System.IO.MemoryMappedFiles.MemoryMappedFileAccess.Read);
            int stamp=read.ReadInt32(0);
            Check(stamp>0&&stamp%2==0&&read.ReadInt32(4)==3&&read.ReadInt32(8)==0&&read.ReadInt32(12)==0
                &&read.ReadInt32(16)==1&&read.ReadInt32(20)==1,"mapped seqlock and live flags");
            byte[] buffer=new byte[16738];
            read.ReadArray(24,buffer,0,buffer.Length);
            var decoded=System.Text.Encoding.Unicode.GetString(buffer);
            Check(decoded.StartsWith("def test():\n    return 42\0")&&decoded[8193..].StartsWith("返回答案。\0"),"bounded code and idea only");
            feed.Publish(1,2,null,false,false);
            read.ReadArray(24,buffer,0,buffer.Length);
            Check(read.ReadInt32(0)>stamp&&read.ReadInt32(8)==1&&read.ReadInt32(12)==2&&
                read.ReadInt32(16)==0&&read.ReadInt32(20)==0&&buffer.All(b=>b==0),"switch clears old payload");
            feed.Dispose();
            Check(read.ReadInt32(4)==0,"close invalidates other views");
        }
        using(var runs=new AnswerRuns()){
            var old=runs.Begin();
            var newer=runs.Begin();
            Check(old.IsCancellationRequested&&!runs.Owns(old)&&runs.Owns(newer),"superseded response cannot replace new answer");
            runs.Cancel();
            Check(newer.IsCancellationRequested&&!runs.Owns(newer),"switching task invalidates response");
        }
        var display=new Rectangle(-1600,0,1600,900);
        var pick=CaptureGeometry.Drag(display,new Point(-90,875),new Point(-1300,25));
        Check(pick==new Rectangle(-1300,25,1210,850),"reverse drag on left monitor");
        Check(CaptureGeometry.Drag(display,new Point(-1700,-2),new Point(15,940))==display,"selection constrained to source monitor");
        Check(!CaptureGeometry.Allowed(new Rectangle(2,2,15,15))&&!CaptureGeometry.Allowed(new Rectangle(0,0,8000,8000)),
            "skip accidental clicks and excessive image size");
        var pin=new TargetArea((nint)17,42,144,display,pick);
        Check(pin.Matches((nint)17,42,144,display,true),"same active window accepts second hotkey");
        Check(!pin.Matches((nint)16,42,144,display,true)&&!pin.Matches((nint)17,43,144,display,true)&&
              !pin.Matches((nint)17,42,96,display,true)&&!pin.Matches((nint)17,42,144,display,false)&&
              !pin.Matches((nint)17,42,144,new Rectangle(-1590,0,1600,900),true),"no direct send after foreground, process, DPI, occlusion or placement changes");
        Console.WriteLine("Offline checks: "+count);
    }
    static async Task<int> Main(string[] args){
        if(args.Length==0){await Offline();return 0;}
        if(args[0]=="--pad-session"){
            using var feed=new AnswerSession();
            feed.Publish(0,0,new Answer("def twice(n):\n    return n * 2","将输入乘以二。"),true,true,true);
            var start=new System.Diagnostics.ProcessStartInfo(Path.GetFullPath(args[1])){UseShellExecute=false};
            start.ArgumentList.Add("--check-feed");start.ArgumentList.Add("--session");start.ArgumentList.Add(feed.Id);
            start.ArgumentList.Add(args.Contains("--installed")?"--installed":"--local");
            using var process=System.Diagnostics.Process.Start(start)!;
            async Task<bool> WaitMarker(string marker){
                for(int i=0;i<220;i++){
                    if(File.Exists(marker))return true;
                    if(process.HasExited)return false;
                    await Task.Delay(40);
                }
                return false;
            }
            if(await WaitMarker("received.live")){
                feed.Publish(0,0,new Answer("def triple(n):\n    return n * 3","乘三。"),false,true);
                if(await WaitMarker("switched.live"))feed.Dispose();
            }
            using var end=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await process.WaitForExitAsync(end.Token);
            Console.WriteLine("pad-session exit="+process.ExitCode);
            return process.ExitCode;
        }
        if(args[0]!="--cloud-card")return 2;
        try{
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(65));
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var result=await Qwen.SolveAsync(Qwen.Client,KeyVault.Read(),Card(),Language,"严格按题图中的函数签名，仅用两行实现函数。",timeout.Token);
            string compact=string.Concat(result.Code.Where(ch=>!char.IsWhiteSpace(ch)));
            bool correct=compact is "deftwice(n):returnn*2" or "deftwice(n):return2*n" or "deftwice(n):returnn+n" or "deftwice(n):returnn<<1";
            Console.WriteLine($"Qwen4-Max card 860x240 | match={correct} | lines={result.Code.Split('\n').Length} | Chinese idea={result.Idea.Any(c=>c>=0x4e00&&c<=0x9fff)} | elapsed ms={clock.ElapsedMilliseconds}");
            return correct?0:5;
        }catch(AnswerError ex){Console.WriteLine(ex.Message);return 6;}
         catch(Exception ex){Console.WriteLine(ex.GetType().Name+" "+ex.InnerException?.GetType().Name);return 7;}
    }
}
