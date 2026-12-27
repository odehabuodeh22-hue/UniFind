import http from 'k6/http';
import ws from 'k6/ws';
import { check, sleep } from 'k6';
import { SharedArray } from 'k6/data';

const baseUrl = __ENV.BASE_URL;
const sessions = new SharedArray('signalr sessions', function () {
  const file = __ENV.SESSIONS_FILE || './signalr-sessions.txt';
  return open(file).split(/\r?\n/).map(line => line.trim()).filter(Boolean).map(line => line.split('|'));
});
const holdSeconds = Number(__ENV.HOLD_SECONDS || 180);
const threadIds = (__ENV.THREAD_IDS || '').split(',').map(v => v.trim()).filter(Boolean);

if (!baseUrl) throw new Error('Set BASE_URL, for example https://staging.unifind.example');
if (sessions.length < 15000 || sessions.slice(0, 15000).some(row => row.length !== 2 || !row[0] || !row[1]))
  throw new Error('SESSIONS_FILE must contain 15,000 lines in cookie|threadId format, with unique authenticated users and authorized threads.');

export const options = {
  scenarios: {
    signalr_connections: {
      executor: 'ramping-vus',
      startVUs: 0,
      stages: [
        { duration: '3m', target: 1000 },
        { duration: '5m', target: 5000 },
        { duration: '7m', target: 10000 },
        { duration: '5m', target: 15000 },
        { duration: '3m', target: 15000 },
        { duration: '3m', target: 0 },
      ],
      gracefulRampDown: '30s',
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    checks: ['rate>0.99'],
  },
};

export default function () {
  if (__VU > 15000) return;
  const cookie = sessions[__VU - 1][0];
  const threadId = sessions[__VU - 1][1];
  const negotiateUrl = `${baseUrl.replace(/\/$/, '')}/hubs/chat/negotiate?negotiateVersion=1`;
  const negotiate = http.post(negotiateUrl, null, {
    headers: { Cookie: cookie, 'Content-Type': 'text/plain' },
    tags: { name: 'signalr_negotiate' },
  });

  const valid = check(negotiate, {
    'negotiate returns 200': r => r.status === 200,
    'negotiate returns connection token': r => {
      try { return Boolean(JSON.parse(r.body).connectionToken); } catch (_) { return false; }
    },
  });
  if (!valid) return;

  const token = JSON.parse(negotiate.body).connectionToken;
  const wsBase = baseUrl.replace(/^http/, 'ws').replace(/\/$/, '');
  const socketUrl = `${wsBase}/hubs/chat?id=${encodeURIComponent(token)}`;

  const result = ws.connect(socketUrl, { headers: { Cookie: cookie }, tags: { name: 'signalr_websocket' } }, socket => {
    socket.on('open', () => {
      socket.send('{"protocol":"json","version":1}\u001e');
    });
    let handshakeComplete = false;
    socket.on('message', data => {
      if (!handshakeComplete && String(data).indexOf('{}\u001e') >= 0) {
        handshakeComplete = true;
        socket.send(JSON.stringify({ type: 1, invocationId: 'join', target: 'JoinThread', arguments: [threadId] }) + '\u001e');
        socket.setInterval(() => {
          socket.send(JSON.stringify({ type: 1, invocationId: 'hb-' + Date.now(), target: 'Heartbeat', arguments: [] }) + '\u001e');
        }, 30000);
      }
    });
    socket.on('error', () => {});
    socket.setTimeout(() => socket.close(), holdSeconds * 1000);
  });

  check(result, { 'websocket upgrade succeeds': r => r && r.status === 101 });
  sleep(1);
}
