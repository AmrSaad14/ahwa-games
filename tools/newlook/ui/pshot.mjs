import {createRequire} from 'module';const r=createRequire('/opt/node-tools/node_modules/');const {chromium}=r('playwright-core');
const b=await chromium.launch({executablePath:'/usr/bin/google-chrome',args:['--no-sandbox','--allow-file-access-from-files']});
const p=await b.newPage({viewport:{width:867,height:390},deviceScaleFactor:2});await p.goto(`file://${process.cwd()}/new.html?app=1&s=play&on=0&seed=5555`);let k=0;
const mv=async()=>p.evaluate(()=>{if(G.busy||G.turn!==0)return 0;const c=G.hand[0].filter(t=>GT.Rules.fits(t,G.chain).length);if(G.need){GT.tap(G.yard[0]);return 1}GT.tap(c[0]);const s=document.querySelector('.spot');if(s)return 2;return 1});
await p.waitForTimeout(1800);await p.screenshot({path:'p0.png'});
for(let i=0;i<60&&k<3;i++){const x=await mv();if(x===2){if(k==0){await p.waitForTimeout(500);await p.screenshot({path:'p1.png'});k=1}await p.evaluate(()=>document.querySelector('.spot').onpointerdown({stopPropagation(){}}))}await p.waitForTimeout(700);const c=await p.evaluate(()=>[G.chain.length,G.turn,G.busy,!!document.querySelector('[data-go]')]);if(c[0]>=11&&c[1]===0&&!c[2]&&k<2){await p.waitForTimeout(500);await p.screenshot({path:'p2.png'});k=2}if(c[3]){await p.waitForTimeout(600);await p.screenshot({path:'p3.png'});k=3}}
await b.close()
