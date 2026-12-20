using System;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Threading;

// One in-memory, session-scoped read-only feed for explicitly opened exercise
// documents. No image, key, prompt, input draft or user file is mapped.
sealed class AnswerSession:IDisposable {
    const int Header=24,IdeaOffset=Header+(8192+1)*2,Size=IdeaOffset+(175+1)*2;
    public string Id {get;}=Guid.NewGuid().ToString("N");
    readonly MemoryMappedFile memory;
    readonly MemoryMappedViewAccessor view;
    int version;
    bool closed;
    internal AnswerSession(){
        memory=MemoryMappedFile.CreateNew(@"Local\CodePractice.Live3."+Id,Size,MemoryMappedFileAccess.ReadWrite);
        view=memory.CreateViewAccessor(0,Size,MemoryMappedFileAccess.Write);
    }
    public void Publish(int id,int language,Answer? answer,bool full,bool on,bool protect=false){
        ObjectDisposedException.ThrowIf(closed,this);
        if(language is <0 or >4||id<0||(id==0)!=(answer!=null))throw new ArgumentException("无效的练习选择");
        var contents=new byte[Size-Header];
        if(answer!=null){
            if(answer.Code.Length>Qwen.MaxCode||answer.Idea.Length>Qwen.MaxIdea)throw new ArgumentOutOfRangeException(nameof(answer));
            Encoding.Unicode.GetBytes(answer.Code,0,answer.Code.Length,contents,0);
            Encoding.Unicode.GetBytes(answer.Idea,0,answer.Idea.Length,contents,IdeaOffset-Header);
        }
        view.Write(0,++version);Thread.MemoryBarrier();
        view.Write(4,3);view.Write(8,id);view.Write(12,language);
        view.Write(16,(full?1:0)|(protect?2:0));view.Write(20,on?1:0);
        view.WriteArray(Header,contents,0,contents.Length);
        Thread.MemoryBarrier();view.Write(0,++version);
        Array.Clear(contents);
    }
    public void Dispose(){
        if(closed)return;
        closed=true;
        view.Write(0,++version);Thread.MemoryBarrier();
        view.WriteArray(4,new byte[Size-4],0,Size-4);
        Thread.MemoryBarrier();view.Write(0,++version);
        view.Dispose();memory.Dispose();
    }
}

sealed class AnswerRuns:IDisposable {
    CancellationTokenSource? active;
    public CancellationToken Begin(){
        Cancel();
        active=new CancellationTokenSource();
        return active.Token;
    }
    public bool Owns(CancellationToken request)=>active?.Token==request&&!request.IsCancellationRequested;
    public void Cancel(){
        var previous=active;active=null;
        previous?.Cancel();previous?.Dispose();
    }
    public void Dispose()=>Cancel();
}
