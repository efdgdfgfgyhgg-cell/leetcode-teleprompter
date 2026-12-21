using System;
using System.Linq;
using System.Text;
using System.Text.Json;

static partial class Qwen {
    internal const string MissingIdea="本题未返回简短思路，可直接练习代码。";
    static readonly JsonDocumentOptions ResponseOptions=new(){MaxDepth=16,AllowTrailingCommas=true};
    static JsonElement Field(JsonElement value,params string[] names){
        if(value.ValueKind==JsonValueKind.Object)
            foreach(var key in names)
                foreach(var prop in value.EnumerateObject())
                    if(string.Equals(prop.Name,key,StringComparison.OrdinalIgnoreCase))return prop.Value;
        return default;
    }
    static string TextValue(JsonElement element)=>element.ValueKind==JsonValueKind.String?element.GetString()??"":"";
    // Only the final assistant content can become a practice answer. Never use
    // reasoning_content, raw HTTP bodies, tool calls or error details as a fallback.
    internal static Answer Parse(string raw,string? language=null){
        if(raw.Length>256*1024)throw new AnswerError("千问返回内容过长。");
        try{
            using var doc=JsonDocument.Parse(raw.TrimStart('\uFEFF'),ResponseOptions);
            var root=doc.RootElement;
            if(Field(root,"error").ValueKind==JsonValueKind.Object)throw new AnswerError("千问服务返回错误，未生成新题。");
            var choices=Field(root,"choices");
            if(choices.ValueKind!=JsonValueKind.Array)choices=Field(Field(root,"output"),"choices");
            if(choices.ValueKind!=JsonValueKind.Array||choices.GetArrayLength()==0)
                throw new AnswerError("响应中缺少答案列表，未生成新题。");
            var choice=choices[0];
            var end=TextValue(Field(choice,"finish_reason"));
            if(end!="stop")throw new AnswerError(end switch{
                "length"=>"本次答案被截断，请缩小题目范围或要求简短解法。",
                "content_filter"=>"本次回答被服务端过滤，未生成新题。",
                _=>"无法确认答案完整，未生成新题。"});
            var message=Field(choice,"message");
            if(!string.IsNullOrWhiteSpace(TextValue(Field(message,"refusal"))))
                throw new AnswerError("千问未能回答，已保留原练习。");
            var content=Field(message,"content");
            string text=TextValue(content);
            if(content.ValueKind==JsonValueKind.Object)text=content.GetRawText();
            if(content.ValueKind==JsonValueKind.Array&&content.GetArrayLength()>0&&
               content.EnumerateArray().All(IsSolution)){
                text=content.GetRawText();
            }else if(content.ValueKind==JsonValueKind.Array){
                var parts=new StringBuilder();
                foreach(var part in content.EnumerateArray()){
                    var kind=TextValue(Field(part,"type"));
                    if(kind is "" or "text" or "output_text")parts.Append(TextValue(Field(part,"text")));
                }
                text=parts.ToString();
            }
            if(string.IsNullOrWhiteSpace(text))throw new AnswerError("千问没有返回答案正文，未生成新题。",needsSolution:true);
            return ReadContent(text.Trim().TrimStart('\uFEFF'),language);
        }catch(JsonException){throw new AnswerError("千问响应不是完整的 JSON，未生成新题。");}
        catch(InvalidOperationException){throw new AnswerError("千问响应包含无效字段，未生成新题。");}
    }
    static string? SingleFence(string text,out string tag,string? language=null){
        tag="";
        var fence=new string((char)96,3);
        int first=text.IndexOf(fence,StringComparison.Ordinal);
        if(first<0){fence="~~~";first=text.IndexOf(fence,StringComparison.Ordinal);}
        if(first<0)return null;
        bool multiple=false;
        while(first>=0){
            int start=text.IndexOf('\n',first+3);
            if(start<0)return null;
            int end=text.IndexOf(fence,start+1,StringComparison.Ordinal);
            if(end<0)return null;
            tag=text[(first+3)..start].Trim().ToLowerInvariant();
            var block=text[(start+1)..end].TrimEnd('\r','\n');
            first=text.IndexOf(fence,end+3,StringComparison.Ordinal);
            if(!multiple&&first<0)return block;
            // Ignore sample input/output blocks and snippets in other languages.
            if(language==null)return null;
            if((tag==""||NormalizeLanguage(tag)==language)&&LooksLikeCode(block,language))return block;
            multiple=true;
        }
        return null;
    }
    // Some responses contain literal line breaks inside JSON strings.
    static string EscapeLineBreaks(string s){
        var result=new StringBuilder(s.Length);
        bool quoted=false,escaped=false;
        foreach(char c in s){
            if(escaped){escaped=false;result.Append(c);continue;}
            if(quoted&&c=='\\')escaped=true;
            if(c=='"')quoted=!quoted;
            if(quoted&&c is '\n' or '\r' or '\t')result.Append(c=='\n'?"\\n":c=='\r'?"\\r":"\\t");
            else result.Append(c);
        }
        return result.ToString();
    }
    static bool LooksLikeCode(string s,string? language=null){
        if(language!="python"&&s.Contains('{')&&s.TrimEnd().TrimEnd(';').EndsWith('}')&&s.Contains('('))return true;
        if(language!=null&&language!="python")return false;
        return s.Split('\n').Any(line=>{
            var t=line.TrimStart();
            return (t.StartsWith("def ",StringComparison.Ordinal)||t.StartsWith("async def ",StringComparison.Ordinal))&&t.Contains('(');
        });
    }
    static bool IsSolution(JsonElement item)=>TextValue(Field(item,"type")) is "" or "solution" or "code"&&
        Field(item,"code","solution","代码").ValueKind!=JsonValueKind.Undefined;
    static string LanguageOf(JsonElement item){
        return NormalizeLanguage(TextValue(Field(item,"language","lang","语言")));
    }
    static string NormalizeLanguage(string tag){
        var name=tag.Trim().Replace(" ","").ToLowerInvariant();
        return name switch{
            "python3" or "py" or "py3"=>"python","c++" or "g++"=>"cpp","c#"=>"csharp","golang"=>"go",_=>name};
    }
    static Answer ReadContent(string original,string? language,int depth=0,string idea=""){
        string s=original;
        for(int pass=0;pass<6;pass++){
            try{
                using var parsed=JsonDocument.Parse(s,ResponseOptions);
                var root=parsed.RootElement;
                // Some endpoints return a list of independent algorithms. Prefer
                // explicitly matching entries and validate each one in isolation.
                if(root.ValueKind==JsonValueKind.Array){
                    if(root.GetArrayLength()>1){
                        if(depth>0||language==null||root.GetArrayLength()>32)break;
                        var choices=root.EnumerateArray().Where(IsSolution)
                            .Where(v=>LanguageOf(v)==language||LanguageOf(v)=="")
                            .OrderByDescending(v=>LanguageOf(v)==language);
                        foreach(var choice in choices){
                            try{return ReadContent(choice.GetRawText(),language,depth+1,idea);}
                            catch(AnswerError){continue;}
                        }
                        break;
                    }
                    if(root.GetArrayLength()==0)break;
                    root=root[0];
                }
                if(root.ValueKind==JsonValueKind.String){s=TextValue(root).Trim();continue;}
                if(TextValue(Field(root,"type")) is "reasoning" or "thinking")break;
                if(language!=null&&LanguageOf(root) is {Length:>0} named&&named!=language)break;
                var explanation=TextValue(Field(root,"idea","explanation","思路","解题思路"));
                if(!string.IsNullOrWhiteSpace(explanation))idea=explanation;
                var value=Field(root,"code","solution","代码");
                if(value.ValueKind==JsonValueKind.Undefined){
                    var nested=Field(root,"answer","result","data","solutions","答案");
                    if(nested.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.String))break;
                    s=nested.GetRawText();continue;
                }
                if(value.ValueKind==JsonValueKind.Object){s=value.GetRawText();continue;}
                string code=TextValue(value);
                if(value.ValueKind==JsonValueKind.Array&&value.EnumerateArray().All(v=>v.ValueKind==JsonValueKind.String))
                    code=string.Join("\n",value.EnumerateArray().Select(TextValue));
                if(string.IsNullOrWhiteSpace(code))throw new AnswerError("本次没有识别到代码。",needsSolution:true);
                if(code.TrimStart().StartsWith("{\"",StringComparison.Ordinal)||code.TrimStart().StartsWith("[{",StringComparison.Ordinal)){
                    s=code.Trim();continue;
                }
                // Repair an extra layer of escaping only at structural line breaks.
                // Preserve literal \n inside code strings and regular expressions.
                if(!code.Contains('\n')&&code.Contains("\\n",StringComparison.Ordinal)){
                    var lines=code.Replace("\\r\\n","\\n").Replace("\\n    ","\n    ").Replace("\\n\\t","\n    ");
                    if(LooksLikeCode(lines))code=lines;
                }
                return ValidateAnswer(code,idea,language);
            }catch(JsonException){
                if(s.StartsWith('{')||s.StartsWith('[')){
                    var escaped=EscapeLineBreaks(s);
                    if(s!=escaped){s=escaped;continue;}
                }
                var block=SingleFence(s,out var tag,language);
                if(block!=null){
                    if(tag=="json"||block.TrimStart().StartsWith('{')){s=block.Trim();continue;}
                    if(NormalizeLanguage(tag) is "python" or "java" or "cpp" or "csharp" or "go"){
                        if(language!=null&&NormalizeLanguage(tag)!=language)break;
                        return ValidateAnswer(block,idea,language);
                    }
                    if(tag==""){s=block;continue;}
                    break;
                }
                if(LooksLikeCode(s))return ValidateAnswer(s,idea,language);
                int begin=s.IndexOf('{'),end=s.LastIndexOf('}');
                if(begin>=0&&end>begin&&(begin!=0||end!=s.Length-1)&&s[begin..].TrimStart('{',' ','\r','\n','\t').StartsWith('"')){
                    s=s[begin..(end+1)];continue;
                }
                break;
            }
        }
        throw new AnswerError("千问未返回可用代码。",needsSolution:true);
    }
    static Answer ValidateAnswer(string code,string idea,string? language){
        code=Preview.Normalize(code).Trim('\n').TrimEnd();
        if(code.TrimStart().StartsWith(new string((char)96,3),StringComparison.Ordinal)||code.TrimStart().StartsWith("~~~",StringComparison.Ordinal)){
            var block=SingleFence(code,out var tag,language);
            if(block==null||tag!=""&&language!=null&&NormalizeLanguage(tag)!=language)
                throw new AnswerError("代码块与所选语言不符。",needsSolution:true);
            code=block;
        }
        idea=idea.Trim().Replace('\r',' ').Replace('\n',' ');
        if(string.IsNullOrWhiteSpace(idea))idea=MissingIdea;
        if(string.IsNullOrWhiteSpace(code)||code.Trim()=="NO_SOLUTION")
            throw new AnswerError("千问未返回可用代码。",needsSolution:true);
        if(code.Contains("~~~")||code.Contains(new string((char)96,3))||code.Any(UnsafeCharacter)||idea.Any(UnsafeCharacter))
            throw new AnswerError("答复中有隐藏字符或多个代码块，未替换当前练习。");
        if(code.Length>MaxCode||code.Count(c=>c=='\n')>=MaxRows||code.Split('\n').Any(l=>l.Length>MaxLine))
            throw new AnswerError("代码过长，请限制在 180 行、每行 223 字符、总计 8192 字符内。",needsSolution:true);
        if(language!=null&&!LooksLikeCode(code,language))
            throw new AnswerError("未识别到所选语言的解法。",needsSolution:true);
        if(idea.Length>MaxIdea){
            int end=MaxIdea-1;
            if(char.IsHighSurrogate(idea[end-1]))end--;
            idea=idea[..end]+"…";
        }
        return new(code,idea);
    }
}
