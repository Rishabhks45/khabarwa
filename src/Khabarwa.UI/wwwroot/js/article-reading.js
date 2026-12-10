let state=null;
export function disconnect(){if(!state)return;state.abort.abort();state.observer?.disconnect();cancelAnimationFrame(state.frame);state=null;}
export function observe(article,progress){
    disconnect();
    if(!article||!progress)return;
    const current={abort:new AbortController(),frame:0,observer:null};
    state=current;
    function render(){
        current.frame=0;
        if(!article.isConnected||!progress.isConnected){if(state===current)disconnect();return;}
        const rect=article.getBoundingClientRect();
        const distance=Math.max(1,rect.height-window.innerHeight);
        const percent=rect.height<=window.innerHeight?(rect.top<=0?100:0):Math.max(0,Math.min(100,-rect.top/distance*100));
        progress.firstElementChild.style.transform="scaleX("+(percent/100)+")";
        progress.setAttribute("aria-valuenow",String(Math.round(percent)));
    }
    function schedule(){if(!current.frame)current.frame=requestAnimationFrame(render);}
    window.addEventListener("scroll",schedule,{passive:true,signal:current.abort.signal});
    window.addEventListener("resize",schedule,{signal:current.abort.signal});
    current.observer=new ResizeObserver(schedule);current.observer.observe(article);render();
}
