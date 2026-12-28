import {createRequire} from 'module';const r=createRequire('/opt/node-tools/node_modules/');const {chromium}=r('playwright-core');
const b=await chromium.launch({executablePath:'/usr/bin/google-chrome',args:['--no-sandbox','--allow-file-access-from-files']});let bad=0,maxc=0,minw=99,rounds=0,ov=0;
for(let seed=1;seed<=+(process.argv[2]||30);seed++){const [w,h,i]=[[844,390,'0,47,21,47'],[867,390,'0,0,0,0'],[844,475,'0,0,0,0'],[844,633,'0,0,0,0']][seed%4];const p=await b.newPage({viewport:{width:w,height:h},deviceScaleFactor:1});p.on('pageerror',e=>{bad++;console.log(seed,'js',e.message)});await p.addInitScript(()=>{const st=window.setTimeout;window.setTimeout=(f,t,...a)=>st(f,(t||0)/60,...a)});
await p.goto(`file://${process.cwd()}/new.html?app=1&s=play&on=1&in=${i}&seed=${seed*977}`);
const res=await p.evaluate(async()=>{const G=window.G,w=ms=>new Promise(r=>requestAnimationFrame(()=>r()));let n=0,err=[],stall=0,mx=0,mw=99;
while(!document.querySelector('[data-go]')&&n++<4000){await w();const all=[...G.hand[0],...G.hand[1],...G.yard,...G.chain.map(c=>c.t)];if(new Set(all.map(String)).size!==28||all.length!==28)err.push('tiles '+all.length);
for(let k=1;k<G.chain.length;k++){}
if(G.lay&&G.chain.length){mx=Math.max(mx,G.chain.length);if(!G.lay.ok)err.push('no room '+G.chain.length);const t=G.lay.map(q=>{const hz=q.rot%180!==0;return[q.x,q.y,hz]});}
if(G.busy||G.turn!==0)continue;const c=G.hand[0].filter(t=>GT.Rules.fits(t,G.chain).length);if(G.need)GT.tap(G.yard[0]);else if(c.length){const t=c[n%c.length];GT.tap(t);const s=document.querySelector('.spot');if(s)s.dispatchEvent(new PointerEvent('pointerdown',{bubbles:true}))}}
// the chain's numbers must match, and no two played tiles may overlap
const f=G.chain.findIndex(c=>c.first);for(let k=f+1;k<G.chain.length;k++){const a=G.chain[k-1],c=G.chain[k];if(a.o!==c.i&&!(a.first&&a.t.includes(c.i)))err.push('match')}
const cw=GT.w(),W=G.lay.map(q=>{const hz=q.rot%180!==0,a=hz?cw:cw/2,b=hz?cw/2:cw;return{l:q.x-a,r:q.x+a,t:q.y-b,b:q.y+b}});for(let i=0;i<W.length;i++)for(let j=i+1;j<W.length;j++){const x=Math.min(W[i].r,W[j].r)-Math.max(W[i].l,W[j].l),y=Math.min(W[i].b,W[j].b)-Math.max(W[i].t,W[j].t);if(x>1&&y>1)err.push('over '+x.toFixed(1)+'x'+y.toFixed(1)+' '+i+','+j)}
mw=cw;return{n,err:[...new Set(err)].slice(0,4),mx,mw,done:!!document.querySelector('[data-go]'),score:G.score,c:G.chain.length,ends:GT.Rules.ends(G.chain)}});
rounds++;maxc=Math.max(maxc,res.mx);minw=Math.min(minw,res.mw);if(res.err.length||!res.done){bad++;console.log(seed,JSON.stringify(res))}await p.close()}
console.log('rounds',rounds,'bad',bad,'longest chain',maxc,'smallest tile',minw);await b.close()
