using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

static partial class FollowChecks {
    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint hwnd,int id,uint mods,uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint hwnd,int id);
    static void TestKeys(string? settings){
        var map=settings==null?Hotkeys.Defaults():Hotkeys.Load(settings);
        var file=Path.Combine(AppContext.BaseDirectory,Guid.NewGuid()+".local.json");
        try{
            Hotkeys.Save(file,map);
            var copy=Hotkeys.Load(file);
            Check(map.All(p=>copy[p.Key]==p.Value),"settings round trip");
        }finally{File.Delete(file);}
        var keys=new Hotkeys();
        using var first=new HwndSource(new HwndSourceParameters("hotkey test"));
        using var other=new HwndSource(new HwndSourceParameters("availability test"));
        bool Reserve(Chord chord)=>RegisterHotKey(other.Handle,45,(uint)chord.Mods,(uint)chord.Vk);
        bool Available(Chord chord){
            if(!Reserve(chord))return false;
            return UnregisterHotKey(other.Handle,45);
        }
        var last=map[CommandKey.AlternateMode];
        try{
            Check(map.Values.All(Available),"all seven free initially");
            map[CommandKey.AlternateMode]=map[CommandKey.Capture];
            Check(keys.Enable(first.Handle,map)!=null&&!keys.Active,"duplicate rejected");
            map[CommandKey.AlternateMode]=last;
            if(!Reserve(last))throw new Exception("cannot simulate conflict");
            Check(keys.Enable(first.Handle,map)!=null&&!keys.Active&&map.Values.Where(k=>k!=last).All(Available),
                "last key conflict releases first six");
            UnregisterHotKey(other.Handle,45);
            Check(keys.Enable(first.Handle,map)==null&&keys.Active&&map.Values.All(c=>!Available(c)),
                "all seven registered exclusively");
            foreach(var action in Hotkeys.Actions){
                var chord=map[action];
                var id=0x4351+(int)action;
                var detail=chord.Vk<<16|(int)chord.Mods;
                Check(keys.Match(id,detail,map,out var found)&&found==action&&!keys.Match(id,detail^1,map,out _),
                    "WM_HOTKEY "+action);
            }
            var replacement=new Chord(ModifierKeys.Control|ModifierKeys.Shift,Key.F11);
            map[CommandKey.AlternateMode]=replacement;
            Check(keys.Enable(first.Handle,map)==null&&Available(last)&&!Available(replacement),"live remap releases old key");
            keys.Release();
            Check(!keys.Active&&map.Values.All(Available)&&!keys.Match(0x4357,replacement.Vk<<16|(int)replacement.Mods,map,out _),
                "release all and ignore stale messages");
        }finally{keys.Release();UnregisterHotKey(other.Handle,45);}
    }
}
