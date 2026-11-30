namespace Stopbars.Server;

/// <summary>Status page served at "/" (polls /api/status). Self-contained: no external fonts, scripts or requests.</summary>
static class Dashboard
{
    public const string Html = """
<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>RedBar · Status</title>
<style>
:root{--bg:#0d1117;--surface:#151b23;--raised:#1c2430;--border:#2a3340;--text:#e6edf3;--muted:#8b98a8;--red:#f04438;--green:#12b76a;--amber:#f79009}
@media (prefers-color-scheme:light){:root{--bg:#f6f8fa;--surface:#fff;--raised:#f0f3f6;--border:#d8dee4;--text:#1f2328;--muted:#59636e}}
*{box-sizing:border-box}
body{margin:0;background:var(--bg);color:var(--text);font:14px/1.5 "Segoe UI Variable Text","Segoe UI",system-ui,-apple-system,Inter,Arial,sans-serif}
header{display:flex;align-items:center;gap:12px;padding:14px 24px;background:var(--surface);border-bottom:1px solid var(--border)}
.logo{width:32px;height:32px;border-radius:8px;background:#2a0f10;border:1px solid #5a1c1f;display:flex;align-items:center;justify-content:center;gap:2px}
.logo i{width:4px;height:4px;border-radius:50%;background:var(--red)}
h1{font-size:16px;margin:0;font-weight:600}.sub{color:var(--muted);font-size:12px}
.grow{flex:1}
.pill{display:inline-flex;align-items:center;gap:7px;padding:4px 11px;border:1px solid var(--border);border-radius:99px;background:var(--raised);font-size:12px;font-weight:500}
.dot{width:8px;height:8px;border-radius:50%;background:var(--red)}.ok .dot{background:var(--green)}
main{max-width:1000px;margin:0 auto;padding:24px}
.stats{display:flex;gap:12px;flex-wrap:wrap;margin-bottom:20px}
.stat{flex:1;min-width:140px;background:var(--surface);border:1px solid var(--border);border-radius:10px;padding:12px 16px}
.stat b{display:block;font-size:26px;font-weight:600}.cap{font-size:11px;letter-spacing:.08em;text-transform:uppercase;color:var(--muted);font-weight:600}
.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(230px,1fr));gap:12px}
.card{background:var(--surface);border:1px solid var(--border);border-radius:10px;padding:14px 16px}
.card.live{border-color:color-mix(in srgb,var(--green) 55%,var(--border))}
.card h2{margin:0 0 2px;font-size:17px;font-weight:600;display:flex;justify-content:space-between;align-items:center}
.tag{font-size:11px;font-weight:600;padding:2px 8px;border-radius:99px;background:var(--raised);color:var(--muted)}.live .tag{background:color-mix(in srgb,var(--green) 18%,transparent);color:var(--green)}
.bar{height:6px;border-radius:3px;background:var(--raised);margin:10px 0 8px;overflow:hidden;display:flex}
.bar span:first-child{background:var(--red)}.bar span:last-child{background:var(--green)}
.row{display:flex;justify-content:space-between;color:var(--muted);font-size:12px}
footer{max-width:1000px;margin:0 auto;padding:0 24px 32px;color:var(--muted);font-size:12px}
.tools{display:flex;gap:12px;flex-wrap:wrap;align-items:center;margin-bottom:14px}
.tools input[type=search]{flex:1;min-width:180px;max-width:320px;height:40px;padding:0 12px;border:1px solid var(--border);border-radius:8px;background:var(--surface);color:var(--text);font:inherit}
.tools label.chk{display:inline-flex;align-items:center;gap:8px;min-height:40px;cursor:pointer}
.tools input[type=checkbox]{width:18px;height:18px;accent-color:var(--green)}
:focus-visible{outline:2px solid #4c8dff;outline-offset:2px}
.legend{display:flex;gap:16px;flex-wrap:wrap;color:var(--muted);font-size:12px;margin-left:auto}
.legend i{display:inline-block;width:9px;height:9px;border-radius:50%;margin-right:6px;vertical-align:middle}
.msg{background:var(--surface);border:1px dashed var(--border);border-radius:10px;padding:28px 16px;text-align:center;color:var(--muted)}
.stale{opacity:.55}
.skel{height:78px;border-radius:10px;background:var(--surface);border:1px solid var(--border)}
@media (max-width:520px){header{padding:12px 16px;flex-wrap:wrap}main{padding:16px}.stat b{font-size:22px}.legend{margin-left:0}}
@media (prefers-reduced-motion:no-preference){.card{transition:border-color .2s}}
</style></head><body>
<header><div class="logo"><i></i><i></i><i></i><i></i><i></i></div>
<div><h1>RedBar</h1><div class="sub">Server status</div></div><div class="grow"></div>
<span class="pill" id="conn" role="status" aria-live="polite"><span class="dot" aria-hidden="true"></span><span>Connecting…</span></span></header>
<main>
<noscript><div class="msg">This status page needs JavaScript to show live data.</div></noscript>
<div class="stats">
<div class="stat"><span class="cap">Airports covered</span><b id="nAirports">–</b></div>
<div class="stat"><span class="cap">Controllers online</span><b id="nCtl">–</b></div>
<div class="stat"><span class="cap">Pilots connected</span><b id="nPilots">–</b></div>
<div class="stat"><span class="cap">Uptime</span><b id="up">–</b></div>
</div>
<div class="tools">
<input type="search" id="q" placeholder="Find an airport (ICAO)" aria-label="Find an airport by ICAO code" autocomplete="off" maxlength="4">
<label class="chk"><input type="checkbox" id="onlyCtl"> Controlled only</label>
<span class="legend" aria-hidden="true"><span><i style="background:var(--red)"></i>stopbar on</span><span><i style="background:var(--green)"></i>released</span></span>
</div>
<div class="grid" id="grid" aria-live="off"><div class="skel"></div><div class="skel"></div><div class="skel"></div></div>
<div class="msg" id="empty" hidden></div>
</main>
<footer>Stopbars are a training aid for flight simulation. The radio remains authoritative. Map data © OpenStreetMap contributors (ODbL).</footer>
<script>
const $=id=>document.getElementById(id);
const esc=t=>String(t).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
function fmt(s){const d=Math.floor(s/86400),h=Math.floor(s%86400/3600),m=Math.floor(s%3600/60);return d?`${d}d ${h}h`:h?`${h}h ${m}m`:`${m}m`}
let data=null,at='';
const clock=()=>new Date().toLocaleTimeString([], {hour:'2-digit',minute:'2-digit',second:'2-digit'});
function render(){
  if(!data)return;
  const a=data.airports.slice(),q=$('q').value.trim().toUpperCase(),only=$('onlyCtl').checked;
  $('nAirports').textContent=a.length;
  $('nCtl').textContent=a.filter(x=>x.controllerOnline).length;
  $('nPilots').textContent=a.reduce((s,x)=>s+x.pilots,0);
  $('up').textContent=fmt(data.uptimeSeconds);
  a.sort((x,y)=>(y.controllerOnline-x.controllerOnline)||x.icao.localeCompare(y.icao));
  const shown=a.filter(x=>(!q||x.icao.includes(q))&&(!only||x.controllerOnline));
  $('grid').innerHTML=shown.map(x=>{
    const on=x.total?x.on/x.total*100:0,rel=x.total?x.released/x.total*100:0;
    return x.controllerOnline
      ? `<div class="card live"><h2>${esc(x.icao)}<span class="tag">CONTROLLED</span></h2>
      <div class="bar" role="img" aria-label="${x.on} stopbars on, ${x.released} released, ${x.total} in total"><span style="width:${on}%"></span><span style="width:${rel}%"></span></div>
      <div class="row"><span>${x.on} on · ${x.released} released</span><span>${x.pilots} pilot${x.pilots==1?'':'s'}</span></div></div>`
      : `<div class="card idle"><h2>${esc(x.icao)}<span class="tag">no controller</span></h2>
      <div class="bar" role="img" aria-label="${x.total} stopbars, all off because no controller is online"></div>
      <div class="row"><span>${x.total} stopbars · off</span><span>${x.pilots} pilot${x.pilots==1?'':'s'}</span></div></div>`}).join('');
  const e=$('empty');
  e.hidden=shown.length>0;
  e.textContent=!a.length?'No airports are loaded on this server.':only&&!q&&!shown.length?'No controller is online right now. Switch off "Controlled only" to see all airports.':'No airport matches your search.';
}
async function tick(){
  const c=$('conn');
  try{
    const r=await fetch('/api/status',{cache:'no-store'});
    if(!r.ok)throw new Error(r.status);
    data=await r.json();at=clock();
    c.className='pill ok';c.lastChild.textContent='Online · updated '+at;
    $('grid').classList.remove('stale');render();
  }catch(e){
    c.className='pill';c.lastChild.textContent=data?'Offline · showing data from '+at:'Offline · retrying';
    $('grid').classList.toggle('stale',!!data);
    if(!data){$('grid').innerHTML='';const m=$('empty');m.hidden=false;m.textContent='The server did not answer. This page retries every few seconds.'}
  }
}
$('q').addEventListener('input',render);$('onlyCtl').addEventListener('change',render);
tick();setInterval(tick,3000);
</script></body></html>
""";
}
