import http from 'k6/http';
import { check, sleep } from 'k6';
import { SharedArray } from 'k6/data';

const baseUrl = (__ENV.BASE_URL || '').replace(/\/$/, '');
const sessions = new SharedArray('http sessions', function () {
  const file = __ENV.SESSIONS_FILE || './http-sessions.txt';
  return open(file).split(/\r?\n/).map(line => line.trim()).filter(Boolean);
});

if (!baseUrl) throw new Error('Set BASE_URL, for example https://staging.unifind.example');
if (sessions.length < 15000) throw new Error('SESSIONS_FILE must contain 15,000 distinct authenticated session cookies, one per line.');

export const options = {
  scenarios: {
    authenticated_journeys: {
      executor: 'ramping-vus',
      startVUs: 0,
      stages: [
        { duration: '3m', target: 1000 },
        { duration: '5m', target: 5000 },
        { duration: '7m', target: 10000 },
        { duration: '5m', target: 15000 },
        { duration: '5m', target: 15000 },
        { duration: '3m', target: 0 },
      ],
      gracefulRampDown: '30s',
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<1500', 'p(99)<3000'],
    checks: ['rate>0.99'],
  },
};

export default function () {
  if (__VU > 15000) return;
  const cookie = sessions[__VU - 1];
  const headers = { Cookie: cookie, 'Accept': 'text/html' };
  const paths = ['/Home/Index', '/Items/Index', '/Matches/Index', '/Chat/Index'];

  for (const path of paths) {
    const response = http.get(`${baseUrl}${path}`, {
      headers,
      tags: { journey: path },
    });
    check(response, { [`${path} responds successfully`]: r => r.status === 200 });
    sleep(1);
  }
}
