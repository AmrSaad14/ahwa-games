import {createRequire} from 'module';import fs from 'fs';const r=createRequire('/opt/node-tools/node_modules/');const {chromium}=r('playwright-core');
const D={'1-notch-phone':[844,390,'0,47,21,47',1],'2-long-phone':[867,390,'0,0,0,0',1],'3-normal-phone':[844,475,'0,0,0,0',0],'4-tablet':[844,633,'0,0,0,0',1],'5-small-tablet':[844,528,'0,0,0,0',0]};
const S=process.argv[2]?.split(',')||'home,picker,friend,room,search,domino,domino4,dominoffa,tawla,chess,ludo,estimation,call,guess,round,win,settings,signin,daily,shop,leaders,friends,wheel,prize,race,passpromo,season,noads,starter'.split(',');
const b=await chromium.launch({executablePath:'/usr/bin/google-chrome',args:['--no-sandbox','--allow-file-access-from-files']});let bad=0,tot=0;
for(const [d,[w,h,i,o]] of Object.entries(D)){fs.mkdirSync('out/'+d,{recursive:true});const p=await b.newPage({viewport:{width:w,height:h},deviceScaleFactor:2});
for(const s of S){const er=[];p.removeAllListeners('pageerror');p.on('pageerror',e=>er.push('js:'+e.message));await p.goto(`file://${process.cwd()}/new.html?s=${s}&in=${i}&on=${o}`);await p.evaluate(()=>document.fonts.ready);const c=[...er,...await p.evaluate(()=>window.check?check():['no check'])];tot++;if(c.length){bad++;console.log(d,s,c.slice(0,6).join(' | '))}await p.screenshot({path:`out/${d}/${s}.png`})}}
console.log('screens',tot,'with problems',bad);await b.close()
