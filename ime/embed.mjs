import fs from 'node:fs';
// The elevated setup never loads a DLL from the caller's working directory.
const items=['bin/PracticeTip.dll','../data/NOTICE.md','../data/LICENSE.txt'];
const arrays=items.map((file,i)=>{
  const b=fs.readFileSync(file);
  const lines=[];
  for(let j=0;j<b.length;j+=128) lines.push(b.subarray(j,j+128).join(',')+',');
  return 'const BYTE data'+i+'[]={\n'+lines.join('\n')+'\n};';
});
fs.writeFileSync('obj/assets.inc',arrays.join('\n')+'\n');
