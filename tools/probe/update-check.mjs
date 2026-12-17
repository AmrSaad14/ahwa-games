// Connects to the live server as an old iPhone build, a new one and an old Android build, and prints whether each is told to update.
import { WebSocket } from 'ws';
const url = process.argv[2];
for (const hello of [{ v: 2, build: 6 }, { v: 2, build: 7, platform: 'ios' }, { v: 2, build: 120, platform: 'android' }]) {
  const msgs = await new Promise((res) => {
    const ws = new WebSocket(url); const got = [];
    ws.on('open', () => ws.send(JSON.stringify({ t: 'hello', ...hello })));
    ws.on('message', d => got.push(JSON.parse(d.toString()).t));
    ws.on('error', e => res(['error ' + e.message]));
    setTimeout(() => { ws.close(); res(got); }, 4000);
  });
  console.log(JSON.stringify(hello), msgs.includes('mustUpdate') ? 'MUST UPDATE' : 'ok', msgs.slice(0, 6).join(','));
}
