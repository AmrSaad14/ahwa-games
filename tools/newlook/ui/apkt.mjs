import {createRequire} from 'module';const r=createRequire('/opt/node-tools/node_modules/');const {chromium}=r('playwright-core');
const b=await chromium.launch({executablePath:'/usr/bin/google-chrome',args:['--no-sandbox','--allow-file-access-from-files']});
const c=await b.newContext({viewport:{width:915,height:412},deviceScaleFactor:2,hasTouch:true,isMobile:true});const p=await c.newPage();const er=new Set();
p.on('requestfailed',q=>/ERR_ABORTED/.test(q.failure().errorText)||er.add('missing '+q.url().split('assets/')[1]));p.on('pageerror',e=>er.add(e.message));
await p.goto('file:///tmp/x/assets/index.html');await p.waitForTimeout(1500);
const fr=()=>p.frames().find(f=>/new\.html/.test(f.url()));const at=()=>new URL(fr().url()).searchParams.get('s');
const tap=async(t,w=700)=>{const f=fr();const l=typeof t==='string'&&t[0]==='#'?f.locator(t):f.getByText(t,{exact:false}).first();await l.tap({timeout:4000,force:true});await p.waitForTimeout(w);return at()};
const home=async()=>{await p.evaluate(()=>home());await p.waitForTimeout(900)};
await p.screenshot({path:'/tmp/t-home.png'});
console.log('wheel',await tap('#wb'));await tap('لفّ ببلاش',4900);await p.screenshot({path:'/tmp/t-wheel.png'});console.log('won',await fr().evaluate(()=>[WON,WS[WON]]));console.log('close',await tap('.x'.replace('.x','#dummy')).catch(()=>'-'));await home();
for(const [t,x] of [['1,000','شوف السباق'],['الموسم','شوف الموسم'],['المكافآت'],['المتجر'],['المتصدرين'],['الإعدادات'],['صحابك'],['دخول'],['طاولة'],['شطرنج'],['لودو'],['استميشن'],['العب دلوقتي']]){let o=t+' > '+await tap(t).catch(e=>'FAIL');if(x)o+=' > '+await tap(x).catch(e=>'FAIL');console.log(o);await home()}
for(const s of ['play','domino4','dominoffa','guess','round','win','friend','room','noads','starter','picker','season']){await fr().goto(fr().url().replace(/s=\w+/,'s='+s));await p.waitForTimeout(500)}
console.log('errors',[...er]);await b.close()
