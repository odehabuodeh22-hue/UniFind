# UniFind deployment notes

## Multi-instance support

- SignalR continues to use the Redis backplane when `Redis:ConnectionString` is configured.
- Online presence is now abstracted behind `IOnlinePresence`; production uses Redis sorted sets so multiple application replicas share presence state. Chat clients refresh their connection lease every 30 seconds and disconnected connections are removed.
- Chat message rate limiting now uses an atomic Redis Lua counter in production, shared across replicas.
- HTTP endpoint rate-limit policies (`auth`, `verify`, `user-action`) now use a Redis-backed atomic counter shared across replicas; local in-memory fallback is development-only.
- Upload storage is now configurable through `Storage:UploadsPath`; production startup requires an absolute path and serves `/upload/*` from that location, so replicas can share an RWX volume.
- `/health/ready` checks SQL Server and, when configured, Redis connectivity. Production readiness fails when Redis is absent or disconnected.
- Added tests for local presence semantics and local development HTTP/chat limiters.

## Required production configuration

Set these through the deployment secret/configuration system, never commit credentials:

- `ASPNETCORE_ENVIRONMENT=Production`
- `ConnectionStrings__UniFindDb` to a production SQL Server instance
- `Redis__ConnectionString` to a managed Redis deployment with TLS/authentication as appropriate
- `Smtp__Host` and the remaining SMTP settings
- `DataProtection__KeysPath` to an absolute persistent shared volume mounted identically on every replica
- `ReverseProxy__KnownProxies__0` (and additional entries) to the trusted proxy addresses
- `Storage:UploadsPath` to an absolute durable shared RWX volume mounted identically on every replica
- `CampusLocations` with verified campus coordinates

Apply EF Core migrations once as a release/deployment job before rolling out web replicas. Do not run schema migrations independently from every replica.

## Before a large rollout

Capacity has not been load-tested. Before a large rollout:

1. The configured upload path must be backed by a durable, highly available RWX volume shared by every replica. For cloud deployments, managed object storage is preferable; test deletion, access controls, lifecycle, and disaster recovery. Before switching an existing deployment, copy all current `wwwroot/upload` files to the shared volume without renaming them because database records store their `/upload/{file}` paths.
2. Run integration tests against SQL Server and Redis, including concurrent claim/verification and SignalR send/reconnect flows. SQLite unit tests are not a substitute for SQL Server locking semantics.
3. Execute the k6 scenarios from a dedicated load generator against production-like infrastructure, using 15,000 distinct authenticated test sessions. Record p95/p99 latency, error rate, CPU, memory, SQL connection pool, Redis latency, and reconnect rate.
4. Test failover: kill an application replica, restart Redis/SQL connections, and verify message delivery, presence expiry, and no duplicate claims/messages.
5. Configure centralized logs, metrics, traces, alerting, backups, restore drills, WAF/DDoS protection, and incident procedures.

## Presence semantics

Presence is intentionally approximate. A connection is refreshed by the chat page heartbeat every 30 seconds; after an abrupt network loss, stale presence can remain until the two-minute lease expires. Users are considered online when at least one unexpired connection exists.

## Load-test safety

Never point the 15k k6 scripts at the live student environment. Use a staging deployment, isolated test data, unique test accounts, and explicit operator approval. Ensure the load generator itself has enough CPU/network capacity so it does not become the bottleneck.
