const controls = new WeakMap();
let active = null;
function position(state) {
    const {trigger,panel,kind}=state;
    if(!trigger.isConnected||!panel.isConnected)return;
    const r=trigger.getBoundingClientRect(), pad=12, gap=6;
    const minWidth=Number(panel.dataset.minWidth)||(kind==="calendar"?300:0);
    const width=Math.min(Math.max(r.width,minWidth),window.innerWidth-pad*2);
    panel.style.width=width+"px";
    panel.style.left=Math.max(pad,Math.min(r.left,window.innerWidth-pad-width))+"px";
    const below=window.innerHeight-r.bottom-gap-pad, above=r.top-gap-pad;
    const up=below<Math.min(panel.scrollHeight,kind==="calendar"?355:220)&&above>below;
    const max=Math.max(60,up?above:below);
    panel.style.maxHeight=max+"px";
    panel.style.top=(up?Math.max(pad,r.top-gap-Math.min(panel.scrollHeight,max)):r.bottom+gap)+"px";
}
export function closePanel(trigger) {
    const state=controls.get(trigger);
    if(!state)return;
    state.abort.abort();
    state.observer?.disconnect();
    if(state.panel.matches(":popover-open"))state.panel.hidePopover();
    controls.delete(trigger);
    if(active===state)active=null;
}
function dismiss(state,restore=false) {
    if(state.dismissed)return;
    state.dismissed=true;
    closePanel(state.trigger);
    state.dotnet.invokeMethodAsync("DismissAsync",restore).catch(()=>{});
}
export function openPanel(trigger,panel,dotnet,kind) {
    if(!trigger?.isConnected||!panel?.isConnected)return;
    let state=controls.get(trigger);
    if(state?.panel===panel){position(state);return;}
    if(state)closePanel(trigger);
    if(active)dismiss(active);
    state={trigger,panel,dotnet,kind,abort:new AbortController(),dismissed:false};
    controls.set(trigger,state);active=state;
    const signal=state.abort.signal;
    panel.showPopover();
    position(state);
    const inside=target=>trigger.contains(target)||panel.contains(target);
    document.addEventListener("pointerdown",e=>{if(!inside(e.target))dismiss(state);},{capture:true,signal});
    document.addEventListener("focusin",e=>{if(!inside(e.target))dismiss(state);},{signal});
    document.addEventListener("keydown",e=>{
        if(!inside(e.target))return;
        if(e.key==="Escape"){e.preventDefault();e.stopImmediatePropagation();dismiss(state,true);return;}
        if(kind!=="select")return;
        const options=[...panel.querySelectorAll('[role="option"]:not(:disabled)')];
        const current=options.indexOf(document.activeElement);
        if(e.key==="ArrowDown"||e.key==="ArrowUp"){
            e.preventDefault();e.stopPropagation();
            if(!options.length)return;
            const i=e.key==="ArrowDown"?Math.min(current+1,options.length-1):current<0?options.length-1:Math.max(current-1,0);
            options[i].focus();options[i].scrollIntoView({block:"nearest"});
        }else if(e.key==="Enter"&&document.activeElement?.matches('input[type="search"]')){
            e.preventDefault();e.stopPropagation();options[0]?.click();
        }
    },{capture:true,signal});
    const update=()=>{if(!trigger.isConnected||!panel.isConnected){closePanel(trigger);return;}position(state);};
    window.addEventListener("resize",update,{signal});
    document.addEventListener("scroll",e=>{if(!panel.contains(e.target))update();},{capture:true,passive:true,signal});
    state.observer=new ResizeObserver(update);
    state.observer.observe(trigger);state.observer.observe(panel);
}
