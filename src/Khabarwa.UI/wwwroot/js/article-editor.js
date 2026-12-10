// Only the existing safe line markers are generated. Never inserts HTML.
export function formatLines(el, kind) {
    const text=el.value, start=el.selectionStart??text.length, end=el.selectionEnd??start;
    const marker=kind===1?"## ":kind===2?"**":"- ";
    const wrap=line=>kind===2?"**"+line+"**":marker+line;
    let from=start,to=end,replacement;
    if(start===end){
        // No selection: append a template, preserving all existing text.
        from=to=text.length;
        replacement=(text.trim()?"\n\n":"")+wrap(kind===1?"शीर्षक":kind===2?"महत्वपूर्ण जानकारी":"मुख्य बिंदु");
    }else{
        from=text.lastIndexOf("\n",start-1)+1;
        const last=text.indexOf("\n",Math.max(start,end-1));
        to=last===-1?text.length:last;
        replacement=text.slice(from,to).split("\n").map(line=>{
            if(!line.trim())return line;
            const clean=line.trim().replace(/^##\s+|^-\s+/,"").replace(/^\*\*(.*)\*\*$/,"$1");
            return wrap(clean);
        }).join("\n");
    }
    if(text.length-(to-from)+replacement.length>100000)return text;
    el.setRangeText(replacement,from,to,"end");el.focus();
    return el.value;
}
