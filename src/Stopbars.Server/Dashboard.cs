namespace Stopbars.Server;

/// <summary>Status page served at "/" (polls /api/status). Self-contained: no external fonts, scripts or requests.</summary>
static class Dashboard
{
    public const string Html = """
<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>RedBars · Status</title>
<link rel="icon" href="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 32 32'%3E%3Crect width='32' height='32' rx='7' fill='%23200c0e'/%3E%3Cg fill='%23ff4d3f'%3E%3Ccircle cx='6' cy='16' r='2.4'/%3E%3Ccircle cx='11' cy='16' r='2.4'/%3E%3Ccircle cx='16' cy='16' r='2.4'/%3E%3Ccircle cx='21' cy='16' r='2.4'/%3E%3Ccircle cx='26' cy='16' r='2.4'/%3E%3C/g%3E%3C/svg%3E">
<style>
:root{--bg:#0b0e13;--surface:#11161d;--raised:#171e27;--line:#222b36;--text:#e8edf3;--muted:#8793a3;--red:#ff4d3f;--green:#2fd27f;--amber:#f5a524;--off:#2b3541;--mono:"Cascadia Mono","SF Mono",Consolas,ui-monospace,Menlo,monospace}
@media (prefers-color-scheme:light){:root{--bg:#f5f7fa;--surface:#fff;--raised:#eef1f5;--line:#d6dce4;--text:#1b2430;--muted:#5a6676;--red:#e5321f;--green:#14935a;--amber:#b36b00;--off:#cdd4de}}
*{box-sizing:border-box}
body{margin:0;background:var(--bg);color:var(--text);font:14px/1.5 "Segoe UI Variable Text","Segoe UI",system-ui,-apple-system,Arial,sans-serif}
header{display:flex;align-items:center;gap:12px;padding:14px 24px;background:var(--surface);border-bottom:1px solid var(--line)}
.logo{width:32px;height:32px;border-radius:8px;background:#200c0e;border:1px solid #4a1a1d;display:flex;align-items:center;justify-content:center;gap:2px}
.logo i{width:4px;height:4px;border-radius:50%;background:var(--red)}
h1{font-size:16px;margin:0;font-weight:600}.sub{color:var(--muted);font-size:12px}
.grow{flex:1}
.pill{display:inline-flex;align-items:center;gap:7px;padding:4px 11px;border:1px solid var(--line);border-radius:99px;background:var(--raised);font-size:12px;font-weight:500;font-variant-numeric:tabular-nums}
.dot{width:8px;height:8px;border-radius:50%;background:var(--amber)}.ok .dot{background:var(--green)}
main{max-width:1040px;margin:0 auto;padding:20px 24px 8px}
.facts{display:flex;flex-wrap:wrap;gap:0;margin:0 0 20px;padding:0;border:1px solid var(--line);border-radius:10px;background:var(--surface);overflow:hidden}
.fact{flex:1;min-width:140px;padding:10px 16px;border-right:1px solid var(--line)}.fact:last-child{border-right:0}
.fact b{display:block;font:600 22px/1.2 var(--mono);font-variant-numeric:tabular-nums}
.cap{font-size:11px;letter-spacing:.08em;text-transform:uppercase;color:var(--muted);font-weight:600}
.tools{display:flex;gap:12px 20px;flex-wrap:wrap;align-items:center;margin-bottom:12px}
.tools input[type=search]{flex:1;min-width:180px;max-width:320px;height:40px;padding:0 12px;border:1px solid var(--line);border-radius:8px;background:var(--surface);color:var(--text);font:inherit}
.tools label.chk{display:inline-flex;align-items:center;gap:8px;min-height:40px;cursor:pointer}
.tools input[type=checkbox]{width:18px;height:18px;accent-color:var(--red)}
:focus-visible{outline:2px solid #4c8dff;outline-offset:2px}
.legend{display:flex;gap:16px;flex-wrap:wrap;color:var(--muted);font-size:12px;margin-left:auto}
.legend i,.l{display:inline-block;width:9px;height:9px;border-radius:2px;background:var(--off)}
.legend i{margin-right:6px;vertical-align:-1px}
.legend .on,.l.on{background:var(--red)}.legend .rel,.l.rel{background:var(--green)}
h2.sec{display:flex;align-items:baseline;gap:10px;margin:22px 0 8px;font-size:12px;letter-spacing:.08em;text-transform:uppercase;color:var(--muted);font-weight:600}
h2.sec span{font:500 12px var(--mono);letter-spacing:0;text-transform:none}
.list{border:1px solid var(--line);border-radius:10px;background:var(--surface);overflow:hidden}
.row{display:grid;grid-template-columns:4.6ch minmax(0,1fr) 14ch 9ch;gap:4px 16px;align-items:center;padding:7px 16px;border-top:1px solid var(--line);font-variant-numeric:tabular-nums}
.row:first-child{border-top:0}
.row.live{padding:12px 16px;background:var(--raised)}
.icao{font:600 15px var(--mono);letter-spacing:.02em}
.lamps{display:flex;flex-wrap:wrap;gap:3px}
.none{color:var(--muted);font-size:12px}
.cnt{font:12px var(--mono);color:var(--muted);text-align:right}.live .cnt{color:var(--text)}
.pil{font-size:12px;color:var(--muted);text-align:right}
.live .icao::after{content:"";display:inline-block;width:6px;height:6px;margin-left:7px;border-radius:50%;background:var(--green);vertical-align:2px}
.gh{display:grid;grid-template-columns:1.2em 1fr auto;gap:8px;align-items:center;width:100%;min-height:40px;padding:6px 16px;border:0;border-top:1px solid var(--line);background:transparent;color:var(--text);font:inherit;text-align:left;cursor:pointer}
.gh:first-child{border-top:0}.gh:hover{background:var(--raised)}
.gh .car{color:var(--muted);font:12px var(--mono)}.gh .n{color:var(--muted);font:12px var(--mono)}
.gh .nm{font-weight:600}
.grp .rows{border-top:1px solid var(--line)}
.msg{border:1px dashed var(--line);border-radius:10px;padding:28px 16px;text-align:center;color:var(--muted)}
.stale{opacity:.55}
.skel{height:44px;border-top:1px solid var(--line)}.skel:first-child{border-top:0}
footer{max-width:1040px;margin:0 auto;padding:12px 24px 32px;color:var(--muted);font-size:12px}
@media (max-width:620px){
  header{padding:12px 16px;flex-wrap:wrap}main{padding:16px 16px 8px}.fact b{font-size:19px}.legend{margin-left:0}
  .row{grid-template-columns:4.6ch 1fr auto;grid-template-areas:"i c p" "l l l"}
  .row .icao{grid-area:i}.row .cnt{grid-area:c;text-align:left}.row .pil{grid-area:p}.row .lamps{grid-area:l}
}
</style></head><body>
<header><div class="logo" aria-hidden="true"><i></i><i></i><i></i><i></i><i></i></div>
<div><h1>RedBars</h1><div class="sub">Stopbar status</div></div><div class="grow"></div>
<span class="pill" id="conn" role="status" aria-live="polite"><span class="dot" aria-hidden="true"></span><span>Connecting…</span></span></header>
<main>
<noscript><div class="msg">This status page needs JavaScript to show live data.</div></noscript>
<div class="facts">
<div class="fact"><span class="cap">Airports</span><b id="nAirports">–</b></div>
<div class="fact"><span class="cap">Controlled now</span><b id="nCtl">–</b></div>
<div class="fact"><span class="cap">Pilots</span><b id="nPilots">–</b></div>
<div class="fact"><span class="cap">Uptime</span><b id="up">–</b></div>
</div>
<div class="tools">
<input type="search" id="q" placeholder="ICAO or country" aria-label="Find an airport by ICAO code or country" autocomplete="off" maxlength="20">
<label class="chk"><input type="checkbox" id="onlyCtl"> Controlled only</label>
<span class="legend" aria-hidden="true"><span><i class="on"></i>on (hold short)</span><span><i class="rel"></i>released</span><span><i></i>off</span></span>
</div>
<div id="live"></div>
<div id="rest"><div class="list" aria-hidden="true"><div class="skel"></div><div class="skel"></div><div class="skel"></div></div></div>
<div class="msg" id="empty" hidden></div>
</main>
<footer>Stopbars are a training aid for flight simulation. The radio remains authoritative. Map data © OpenStreetMap contributors (ODbL).</footer>
<script>
const $=id=>document.getElementById(id);
const esc=t=>String(t).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const CC={EB:'Belgium',ED:'Germany',ET:'Germany',EE:'Estonia',EF:'Finland',EG:'United Kingdom',EH:'Netherlands',EI:'Ireland',EK:'Denmark',EL:'Luxembourg',EN:'Norway',EP:'Poland',ES:'Sweden',EV:'Latvia',EY:'Lithuania',GC:'Spain',LB:'Bulgaria',LD:'Croatia',LE:'Spain',LF:'France',LG:'Greece',LH:'Hungary',LI:'Italy',LJ:'Slovenia',LK:'Czechia',LM:'Malta',LO:'Austria',LP:'Portugal',LR:'Romania',LS:'Switzerland',LT:'Türkiye',LY:'Serbia',LZ:'Slovakia'};
const country=i=>CC[i.slice(0,2)]||'Other';
function fmt(s){const d=Math.floor(s/86400),h=Math.floor(s%86400/3600),m=Math.floor(s%3600/60);return d?`${d}d ${h}h`:h?`${h}h ${m}m`:`${m}m`}
let data=null,raw='',at='',openG=new Set(),closedG=new Set();
const clock=()=>new Date().toISOString().slice(11,19)+' UTC';
// A row of lamps: red = stopbar on, green = released, grey = off (no controller). At most 40 lamps, scaled.
function lamps(x){
  if(!x.total)return '<span class="none">no stopbars</span>';
  const n=Math.min(x.total,40);let on=0,rel=0;
  if(x.controllerOnline){on=x.on?Math.max(1,Math.round(x.on*n/x.total)):0;if(x.released&&on>=n)on=n-1;rel=n-on}
  let h='';for(let i=0;i<n;i++)h+=`<i class="l${i<on?' on':i<on+rel?' rel':''}"></i>`;
  return h;
}
function row(x){
  const pil=x.pilots+' pilot'+(x.pilots==1?'':'s');
  const cnt=x.controllerOnline?`${x.on} on · ${x.released} released`:`${x.total} off`;
  const lab=x.controllerOnline?`${x.icao}: ${x.on} stopbars on, ${x.released} released, ${x.total} in total`:`${x.icao}: ${x.total} stopbars, all off because no controller is online`;
  return `<div class="row${x.controllerOnline?' live':''}"><span class="icao">${esc(x.icao)}</span><span class="lamps" role="img" aria-label="${esc(lab)}">${lamps(x)}</span><span class="cnt">${cnt}</span><span class="pil">${pil}</span></div>`;
}
function render(){
  if(!data)return;
  const a=data.airports,q=$('q').value.trim().toUpperCase(),only=$('onlyCtl').checked;
  $('nAirports').textContent=a.length;
  $('nCtl').textContent=a.filter(x=>x.controllerOnline).length;
  $('nPilots').textContent=a.reduce((s,x)=>s+x.pilots,0);
  $('up').textContent=fmt(data.uptimeSeconds);
  const shown=a.filter(x=>(!q||x.icao.includes(q)||country(x.icao).toUpperCase().includes(q))&&(!only||x.controllerOnline));
  const live=shown.filter(x=>x.controllerOnline).sort((x,y)=>x.icao.localeCompare(y.icao));
  const rest=shown.filter(x=>!x.controllerOnline);
  const focus=document.activeElement&&document.activeElement.dataset?document.activeElement.dataset.g:null;
  $('live').innerHTML=live.length?`<h2 class="sec">Controlled now <span>${live.length}</span></h2><div class="list">${live.map(row).join('')}</div>`:'';
  const groups=new Map();
  rest.forEach(x=>{const g=country(x.icao);(groups.get(g)||groups.set(g,[]).get(g)).push(x)});
  const names=[...groups.keys()].sort((x,y)=>(x=='Other')-(y=='Other')||x.localeCompare(y));
  $('rest').innerHTML=rest.length?`<h2 class="sec">${live.length?'Other airports':'Airports'} <span>${rest.length}</span></h2><div class="list">${names.map(g=>{
    const list=groups.get(g).sort((x,y)=>x.icao.localeCompare(y.icao));
    const open=q?true:openG.has(g)&&!closedG.has(g);
    return `<div class="grp"><button class="gh" data-g="${esc(g)}" aria-expanded="${open}"><span class="car" aria-hidden="true">${open?'▾':'▸'}</span><span class="nm">${esc(g)}</span><span class="n">${list.length} airport${list.length==1?'':'s'}</span></button>${open?`<div class="rows">${list.map(row).join('')}</div>`:''}</div>`}).join('')}</div>`:'';
  if(focus){const b=[...document.querySelectorAll('.gh')].find(e=>e.dataset.g===focus);if(b)b.focus()}
  const e=$('empty');
  e.hidden=shown.length>0;
  e.textContent=!a.length?'No airports are loaded on this server.':only&&!q&&!shown.length?'No controller is online right now. Switch off "Controlled only" to see all airports.':'No airport matches your search.';
}
$('rest').addEventListener('click',ev=>{
  const b=ev.target.closest('.gh');if(!b)return;
  const g=b.dataset.g,isOpen=b.getAttribute('aria-expanded')==='true';
  if(isOpen){openG.delete(g);closedG.add(g)}else{openG.add(g);closedG.delete(g)}
  render();
});
async function tick(){
  const c=$('conn');
  try{
    const r=await fetch('/api/status',{cache:'no-store'});
    if(!r.ok)throw new Error(r.status);
    const t=await r.text();at=clock();
    c.className='pill ok';c.lastChild.textContent='Online · updated '+at;
    $('rest').classList.remove('stale');$('live').classList.remove('stale');
    if(t!==raw){raw=t;data=JSON.parse(t);render()}
  }catch(e){
    c.className='pill';c.lastChild.textContent=data?'Offline · showing data from '+at:'Offline · retrying';
    $('rest').classList.toggle('stale',!!data);$('live').classList.toggle('stale',!!data);
    if(!data){$('rest').innerHTML='';const m=$('empty');m.hidden=false;m.textContent='The server did not answer. This page retries every few seconds.'}
  }
}
$('q').addEventListener('input',render);$('onlyCtl').addEventListener('change',render);
tick();setInterval(tick,3000);
</script></body></html>
""";
}
