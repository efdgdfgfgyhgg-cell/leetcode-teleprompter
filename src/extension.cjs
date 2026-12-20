const v=require('vscode'),fs=require('fs'),path=require('path')
const bank=require('../data/hot100.json')
exports.activate=ctx=>{
 const deco=v.window.createTextEditorDecorationType({})
 let current,question,settings
 function stop(){
   if(current&&v.window.visibleTextEditors.includes(current))current.setDecorations(deco,[])
   current=null
 }
 function draw(){
   if(!current||v.window.activeTextEditor!==current)return
   current.setDecorations(deco,[])
   const sel=current.selection,pos=sel.active,doc=current.document
   if(!sel.isEmpty||pos.character!==doc.lineAt(pos.line).text.length)return
   const ref=question.code[settings.language].split('\n')
   const typed=doc.getText(new v.Range(0,0,pos.line,pos.character)).replace(/\r/g,'').split('\n')
   if(pos.line>=ref.length)return
   for(let i=0;i<pos.line;i++)if(typed[i].trim()!==ref[i].trim())return
   const text=typed.at(-1).trimStart(),target=ref[pos.line].trimStart()
   const ok=target.startsWith(text)
   const rest=ok?target.slice(text.length):''
   let help=settings.language==='python'&&question.steps?question.steps[pos.line]:question.idea
   if(!ok)help='与示例不同，请检查当前行。'
   if(pos.line===ref.length-1&&!rest&&ok)help='已完成本题'
   const range=new v.Range(pos,pos)
   const decorations=[{range,renderOptions:{after:{contentText:rest,color:new v.ThemeColor('editorGhostText.foreground')}}}]
   if(settings.showHint)decorations.push({range,renderOptions:{after:{contentText:'    '+(settings.language==='python'?'# ':'// ')+help,color:new v.ThemeColor('descriptionForeground')}}})
   current.setDecorations(deco,decorations)
 }
 ctx.subscriptions.push(deco,v.commands.registerCommand('leetcodeTeleprompter.start',async()=>{
   const cfg=JSON.parse(fs.readFileSync(path.join(ctx.extensionPath,'config.json'),'utf8').replace(/^\uFEFF/,''))
   const pick=await v.window.showQuickPick(bank.map(q=>({label:q.id+'  '+q.title,description:q.topic,item:q})),{placeHolder:'选择题目 · '+cfg.language})
   if(!pick)return
   if(!Object.hasOwn(pick.item.code,cfg.language))return v.window.showErrorMessage('config.json 中的语言无效')
   stop()
   question=pick.item;settings=cfg
   const doc=await v.workspace.openTextDocument({language:cfg.language,content:''})
   current=await v.window.showTextDocument(doc)
   draw()
 }),v.commands.registerCommand('leetcodeTeleprompter.stop',stop),
 v.window.onDidChangeTextEditorSelection(draw),v.window.onDidChangeActiveTextEditor(draw),
 v.workspace.onDidChangeTextDocument(draw),v.workspace.onDidCloseTextDocument(doc=>{if(doc===current?.document)stop()}))
}
