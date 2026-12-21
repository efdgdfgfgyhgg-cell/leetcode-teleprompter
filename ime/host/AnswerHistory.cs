using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

sealed record SavedAnswer(Guid Id,DateTimeOffset Created,string Title,int Language,Answer Solution,string Draft) {
    public static SavedAnswer Create(int language,Answer answer){
        var now=DateTimeOffset.Now;
        return new(Guid.NewGuid(),now,$"拍题 {now:MM-dd HH:mm:ss}",language,answer,"");
    }
    internal Answer PracticeSolution {get;}=Language==0&&Solution is {Code.Length:>0 and <=Qwen.MaxCode}
        ?PythonComments.Practice(Solution):Solution!;
    internal bool Completed=>Language==0
        ?Preview.Prefix(Draft,true).TrimEnd('\n')==PracticeSolution.Code
        :Preview.Normalize(Draft)==Solution.Code;
    public string Progress=>Draft.Length==0?"未开始":Completed?"已完成":"练习中";
    public bool Valid()=>Id!=Guid.Empty&&Language is >=0 and <5&&Draft!=null&&
        !string.IsNullOrWhiteSpace(Title)&&Title.Length<=48&&!Title.Any(char.IsControl)&&
        Solution is {Code.Length:>0 and <=Qwen.MaxCode,Idea.Length:>0 and <=Qwen.MaxIdea}&&
        Solution.Code.Split('\n').All(line=>line.Length<=Qwen.MaxLine)&&Solution.Code.Count(c=>c=='\n')<Qwen.MaxRows;
}

// One encrypted file per capture. A bad file must not prevent opening the others.
sealed class AnswerHistory(string folder) {
    string FileFor(Guid id)=>Path.Combine(folder,id.ToString("N")+".dpapi");
    string ModePath=>Path.Combine(folder,"whole.flag");
    public bool Whole=>File.Exists(ModePath);
    public bool SetWhole(bool value){
        try{
            if(value){Directory.CreateDirectory(folder);File.WriteAllText(ModePath,"1");}
            else if(File.Exists(ModePath))File.Delete(ModePath);
            return true;
        }catch(Exception e)when(StorageError(e)){return false;}
    }
    static bool StorageError(Exception e)=>e is IOException or UnauthorizedAccessException or
        CryptographicException or JsonException or System.Security.SecurityException;
    public bool Save(SavedAnswer item){
        if(!item.Valid())return false;
        var path=FileFor(item.Id);
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            Directory.CreateDirectory(folder);
            var bytes=JsonSerializer.SerializeToUtf8Bytes(item);
            try{
                File.WriteAllBytes(temp,ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser));
                File.Move(temp,path,true);
            }finally{Array.Clear(bytes);}
            return true;
        }catch(Exception e)when(StorageError(e)){return false;}
        finally{try{File.Delete(temp);}catch(Exception e)when(StorageError(e)){}}
    }
    public List<SavedAnswer> Read(out int skipped){
        skipped=0;
        var items=new List<SavedAnswer>();
        if(!Directory.Exists(folder))return items;
        try{
            foreach(var path in Directory.EnumerateFiles(folder,"*.dpapi")){
                try{
                    var bytes=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
                    try{
                        var item=JsonSerializer.Deserialize<SavedAnswer>(bytes);
                        if(item==null||!item.Valid()||!string.Equals(path,FileFor(item.Id),StringComparison.OrdinalIgnoreCase))
                            skipped++;
                        else items.Add(item);
                    }finally{Array.Clear(bytes);}
                }catch(Exception e)when(StorageError(e)){skipped++;}
            }
        }catch(Exception e)when(StorageError(e)){skipped++;}
        return items.OrderBy(x=>x.Created).ToList();
    }
}
