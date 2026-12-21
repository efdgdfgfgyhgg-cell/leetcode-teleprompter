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
            Hotkeys.Save(file,map,true);
            var copy=Hotkeys.Load(file,out var startup);
            Check(startup&&map.All(p=>copy[p.Key]==p.Value),"settings and global startup round trip");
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
            map[CommandKey.AlternateMode]=map[CommandKey.Previous];
            Check(keys.Enable(first.Handle,map)!=null&&!keys.Active,"non-capture duplicate rejected");
            var capture=map[CommandKey.Capture];
            int detailCapture=capture.Vk<<16|(int)capture.Mods;
            map[CommandKey.AlternateMode]=capture;
            Check(keys.Enable(first.Handle,map)==null&&keys.Match(0x4351,detailCapture,map,out var chosen)&&
                chosen==CommandKey.Capture&&!keys.Match(0x4357,detailCapture,map,out _)&&!keys.Waiting&&
                keys.Warning.Length>0&&Available(last),"same chord goes to capture only");
            keys.Release();
            map[CommandKey.AlternateMode]=last;
            if(!Reserve(last))throw new Exception("cannot simulate conflict");
            Check(keys.Enable(first.Handle,map)==null&&keys.Active&&keys.Waiting&&
                keys.Match(0x4351,detailCapture,map,out _)&&!keys.Registered(CommandKey.AlternateMode)&&
                map.Values.Where(k=>k!=last).All(c=>!Available(c)),"secondary conflict keeps capture and other five");
            UnregisterHotKey(other.Handle,45);
            keys.RegisterMissing(map);
            Check(!keys.Waiting&&keys.Warning==""&&!Available(last),"released secondary key returns automatically");
            keys.Release();
            if(!Reserve(capture))throw new Exception("cannot simulate screenshot conflict");
            Check(keys.Enable(first.Handle,map)==null&&keys.Waiting&&!keys.Match(0x4351,detailCapture,map,out _)&&
                keys.Warning.Contains(capture.ToString())&&keys.Registered(CommandKey.Next),"external capture conflict reported");
            UnregisterHotKey(other.Handle,45);
            keys.RegisterMissing(map);
            Check(!keys.Waiting&&keys.Match(0x4351,detailCapture,map,out _)&&!Available(capture),"capture recovered without restart");
            keys.Release();
            keys.RegisterMissing(map);
            Check(!keys.Active&&map.Values.All(Available),"retry cannot reclaim keys while disabled");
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
            var top=new Chord(ModifierKeys.Control|ModifierKeys.Alt,Key.D0);
            var pad=new Chord(top.Mods,Key.NumPad0);
            int topDetail=0x30<<16|3,padDetail=0x60<<16|3;
            Check(top.Vk==0x30&&pad.Vk==0x60&&top.Matches(CommandKey.Capture,pad)&&pad.Matches(CommandKey.Capture,top)
                &&!top.Matches(CommandKey.Next,pad)&&!top.MatchesCapture(new Chord(top.Mods,Key.Insert))
                &&!top.MatchesCapture(new Chord(ModifierKeys.Control,Key.NumPad0)),"zero aliases only for capture with same modifiers");
            map[CommandKey.Capture]=top;
            map[CommandKey.AlternateMode]=pad;
            Check(keys.Enable(first.Handle,map)==null&&!Available(top)&&!Available(pad)&&!keys.Registered(CommandKey.AlternateMode)
                &&keys.Match(0x4351,topDetail,map,out var primary)&&primary==CommandKey.Capture
                &&keys.Match(Hotkeys.OtherZeroId,padDetail,map,out var alternate)&&alternate==CommandKey.Capture
                &&!keys.Match(Hotkeys.OtherZeroId,topDetail,map,out _),"both Windows zero keys route to capture with priority");
            keys.Release();
            Check(Available(top)&&Available(pad)&&!keys.Match(Hotkeys.OtherZeroId,padDetail,map,out _),"both zeros released, stale messages ignored");
            map[CommandKey.AlternateMode]=replacement;
            if(!Reserve(top))throw new Exception("could not simulate top-row conflict");
            Check(keys.Enable(first.Handle,map)==null&&keys.Waiting&&keys.Registered(CommandKey.Capture)
                &&keys.CaptureDisplay(top)==pad&&keys.Match(Hotkeys.OtherZeroId,padDetail,map,out _),"numpad works when top zero is occupied");
            UnregisterHotKey(other.Handle,45);
            keys.RegisterMissing(map);
            Check(!keys.Waiting&&!Available(top)&&!Available(pad),"both zeros restored after conflict");
            map[CommandKey.Capture]=pad;
            Check(keys.Enable(first.Handle,map)==null&&keys.Match(0x4351,padDetail,map,out _)
                &&keys.Match(Hotkeys.OtherZeroId,topDetail,map,out _)&&Chord.Parse(pad.ToString())==pad,"numpad-first configuration and persistence");
            map[CommandKey.Capture]=Chord.Parse("Ctrl+Alt+Q");
            Check(keys.Enable(first.Handle,map)==null&&Available(top)&&Available(pad)
                &&!keys.Match(Hotkeys.OtherZeroId,topDetail,map,out _),"remapping capture frees both zeros");
        }finally{keys.Release();UnregisterHotKey(other.Handle,45);}
    }
}
