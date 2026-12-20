import fs from 'node:fs';
import assert from 'node:assert/strict';
import {fileURLToPath} from 'node:url';
process.chdir(fileURLToPath(new URL('.',import.meta.url)));
const data=JSON.parse(fs.readFileSync('../data/hot100.json','utf8'));
const langs=['python','java','cpp','csharp','go'];
const out=['// Derived from data/hot100.json (CC BY-SA 4.0), see data/NOTICE.md.'];
const lit=s=>{
    assert.ok(typeof s==='string' && !s.includes('\0') && !s.includes('\r'));
    return 'L'+JSON.stringify(s).replaceAll('?', '\\?');
};
assert.equal(new Set(data.map(q=>q.id)).size,100);
assert.equal(data.length,100);
for(const q of data){
    assert.ok(Number.isSafeInteger(q.id)&&q.id>0);
    assert.equal(q.steps.length,q.code.python.split('\n').length);
    out.push('static const wchar_t* const step'+q.id+'[]={'+q.steps.map(lit).join(',')+'};');
}
out.push('static const Lesson bank[]={');
for(const q of data) for(const lang of langs) {
    const s=q.code[lang];
    assert.ok(s.length>0&&s.length<2048&&!s.includes('\t')&&!s.endsWith('\n'));
    assert.ok(s.split('\n').every(line=>line.length<220));
    assert.ok([q.idea,...q.steps].every(x=>x.length<160));
    out.push('{'+[q.id,lit(lang),lit(q.title),lit(s),lit(q.idea),lang==='python'?'step'+q.id:'nullptr'].join(',')+'},');
}
out.push('};');
fs.mkdirSync('obj',{recursive:true});
fs.writeFileSync('obj/lessons.inc',out.join('\n')+'\n');
console.log('Packed '+data.length+' questions × '+langs.length+' languages');
