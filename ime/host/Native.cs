using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.Json;

enum Phase { Idle,Match,Mismatch,Complete,Selected,Away,NoLayout,OutOfRange,Paused,NotAtEnd,Failed }

[StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
struct Snapshot {
    public int version,mode,activations,deactivations;
    public int registration,activation,cleanup,edits,layouts,sessions,changes,error;
    public int x,y,right,bottom;
    public Phase phase;
    public int line;
    [MarshalAs(UnmanagedType.ByValTStr,SizeConst=224)] public string tail;
    [MarshalAs(UnmanagedType.ByValTStr,SizeConst=176)] public string idea;
    public readonly string PathName=>mode switch {1=>"Windows 配置激活",2=>"本进程 COM 加载",_=>"未激活"};
    public readonly object Summary()=>new {mode,activations,deactivations,registration=registration.ToString("X8"),
        activation=activation.ToString("X8"),cleanup=cleanup.ToString("X8"),edits,layouts,sessions,
        error=error.ToString("X8"),phase=phase.ToString(),line,x,y,right,bottom};
}
static class Native {
    const string FileName="PracticeTip.dll";
    [DllImport(FileName)] static extern int PracticeStart(nint root,int question,int lang,int profile);
    [DllImport(FileName)] static extern int PracticeSelect(int question,int lang,int enabled);
    [DllImport(FileName,CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int PracticeUseAnswer(int lang,string code,string idea,int enabled);
    [DllImport(FileName)] static extern int PracticePoll(out Snapshot report,int size,int force);
    [DllImport(FileName)] static extern int PracticeStop();
    [DllImport(FileName)] public static extern int DllCanUnloadNow();
    public static void Start(nint root,int id,int lang,bool profile){
        if(Marshal.SizeOf<Snapshot>()!=872)throw new InvalidOperationException("DLL 数据结构不一致");
        Marshal.ThrowExceptionForHR(PracticeStart(root,id,lang,profile?1:0));
    }
    public static void Select(int id,int lang,bool on)=>Marshal.ThrowExceptionForHR(PracticeSelect(id,lang,on?1:0));
    public static void Select(Answer answer,int lang,bool on)=>Marshal.ThrowExceptionForHR(PracticeUseAnswer(lang,answer.Code,answer.Idea,on?1:0));
    public static Snapshot Read(bool force=false){
        Marshal.ThrowExceptionForHR(PracticePoll(out var s,Marshal.SizeOf<Snapshot>(),force?1:0));
        return s;
    }
    public static void Stop()=>Marshal.ThrowExceptionForHR(PracticeStop());
}
class Report {
    public readonly List<object> rows=new();
    public int failures;
    public void Add(string name,Snapshot sample,bool pass,double? errorPx=null){
        rows.Add(new{name,pass,errorPx,snapshot=sample.Summary()});
        if(!pass)failures++;
    }
    public void Save(string file,string? problem=null){
        Native.Stop();
        var end=Native.Read();
        var unloaded=Native.DllCanUnloadNow()==0;
        Add("deactivate",end,end.activations==end.deactivations&&end.activations>0&&end.mode==0&&
            (end.registration!=0||end.cleanup==0)&&unloaded);
        if(problem!=null)failures++;
        File.WriteAllText(file,JsonSerializer.Serialize(new{failures,problem,unloaded,rows},new JsonSerializerOptions{WriteIndented=true}));
        Environment.ExitCode=failures==0?0:1;
    }
}
