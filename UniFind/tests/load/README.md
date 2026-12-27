# UniFind load tests (staging only)

These scenarios are intentionally configured for 15,000 distinct authenticated test users. Do not run them against production or real student data.

## Prepare isolated test data

- Create 15,000 dedicated staging accounts.
- Sign in each account and export its complete authentication cookie into `http-sessions.txt`, one cookie header value per line.
- For SignalR, create 15,000 distinct chat threads where each corresponding test user is authorized, then create `signalr-sessions.txt` with one line per user in `cookie|thread-guid` format.
- Keep these files outside source control. They contain live credentials. Never commit them or share them in chat.
- Ensure the load generator has enough CPU, memory, file descriptors, and network bandwidth. A single generator may itself become the bottleneck.

## Run

```bash
k6 run -e BASE_URL=https://staging.example -e SESSIONS_FILE=./http-sessions.txt tests/load/http-journey-15k.js
k6 run -e BASE_URL=https://staging.example -e SESSIONS_FILE=./signalr-sessions.txt tests/load/signalr-15k.js
```

The SignalR scenario negotiates, upgrades to WebSocket, joins an authorized thread, and sends periodic presence heartbeats. It does not yet constitute a full chat message throughput test; add a separate isolated message workload only after test data and cleanup are prepared.

Record p50/p95/p99 latency, error rate, successful websocket upgrades, reconnects, application CPU/memory, SQL connection pool usage, SQL wait stats, Redis latency/CPU/memory, and network throughput. Repeat after a replica restart and Redis failover.
