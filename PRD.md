# PRD: signalr-spec

## Contract-First Realtime API Toolchain for SignalR and WebSockets

### 1. Elevator Pitch

OpenAPI gave REST a contract. signalr-spec gives realtime the same — a machine-readable schema format, a code-first generator, a contract verifier, a fuzzer, and a runtime proxy that enforce bidirectional streaming contracts with the same rigor Swagger brought to CRUD.

### 2. Problem Statement

Realtime APIs (SignalR, raw WebSockets) have no standardized contract format. This creates:

- **No diffing** — you cannot see what changed between hub versions
- **No typed clients** — every client is handwritten or mirrors server internals
- **No conformance testing** — fuzzers can validate request/response shapes but not *realtime semantics* (reconnection, streaming direction, backpressure, state survival)
- **No transport-aware linting** — SSE, WebSockets, and Long Polling have different capabilities; your schema does not encode which transport needs which capability
- **No API surface discovery** — new team members must read hub source to understand available methods and their stream directions

### 3. Target Users

| Persona | Pain Point | How signalr-spec Helps |
|---|---|---|
| .NET backend dev | Hubs proliferate without documentation | Source generator emits schema from `[Hub]` + `HubCallerContext` usage |
| Frontend/mobile TS dev | Guessing method signatures from C# code | Generated typed clients with stream-aware APIs |
| API platform team | Cannot version or review realtime surfaces | Schema diff + breaking change detection |
| SRE / QA | Cannot stress-test WebSocket contracts | Realtime fuzzer that validates schema conformance under reconnection, reordering, and backpressure |
| Protocol designer | Designing new hub APIs without tooling | Schema-first authoring with lint-level feedback |

### 4. Schema Model (Core Contribution)

The schema extends OpenAPI/AsyncAPI concepts but introduces primitives unique to realtime:

#### 4.1 Method Shape

```yaml
methods:
  SendMessage:
    in:                        # client→server
      roomId: string
      message: string
    out:                       # server→client (void if omitted)
      type: object
      properties:
        status: string
    direction: invoke          # | streamIn | streamOut | streamBidi
    auth: [Authenticated]      # required roles / policies
    reconnectState: boolean   # does server rehydrate state on reconnect?
    backpressure:             # how does server handle client flooding?
      strategy: drop           # | buffer(n) | reject | none
      maxRate: 100/s
    errors:                   # typed error frames this method emits
      - $ref: "#/errors/RateLimit"
      - $ref: "#/errors/InvalidRoom"
    tags: [chat, messaging]
```

#### 4.2 Stream Primitives (No REST Equivalent)

| Stream Type | in | out | Semantics |
|---|---|---|---|
| `invoke` | fixed | fixed/void | Traditional RPC — client calls, server responds once |
| `streamIn` | stream | fixed | Client pushes a sequence, server responds once (e.g., upload progress) |
| `streamOut` | fixed | stream | Client calls once, server pushes a sequence (e.g., notifications) |
| `streamBidi` | stream | stream | Both sides push arbitrarily (e.g., game state sync) |

Each stream type generates a *different client API shape*:

```typescript
// invoke
const result = await hub.invoke("SendMessage", { roomId, message });

// streamIn
await hub.streamIn("UploadFile", items, { onProgress });

// streamOut
for await (const msg of hub.stream("Notifications", { userId })) { ... }

// streamBidi
const channel = hub.bidi("GameSync");
channel.send({ input: "left" });
for await (const state of channel.receive()) { ... }
```

#### 4.3 Reconnection State Machine

The schema must encode *what state survives a reconnect*. This is uniquely hard because SignalR reconnects silently:

```yaml
reconnect:
  strategy: automatic          # | manual | disabled
  statePreservation:
    hubSubscriptions: true     # server remembers which streams you subscribed to
    callbacks: false           # in-flight Invoke callbacks are lost
    connectionScopedData: partial  # via [HubConnectionContext] attributes
  timeout: 30s
  maxRetries: 5
```

The verifier checks: if `reconnect.statePreservation.hubSubscriptions: true`, the server *must* have a mechanism (hub filter, middleware) to re-establish subscriptions.

#### 4.4 Transport-Gated Capabilities

Each transport supports a subset of features. The schema declares which transports are available. The linter flags mismatches:

| Transport | Client→Server Stream | Server→Client Stream | Bidirectional |
|---|---|---|---|
| WebSockets | ✅ | ✅ | ✅ |
| SSE | ❌ | ✅ | ❌ |
| Long Polling | ✅ (via POST) | ❌ (poll-based, unidi) | ❌ |

**Lint error:** `Hub 'ChatHub' declares streamBidi but transport list includes 'SSE' — SSE cannot send client-to-server messages after initial handshake.`

### 5. Toolchain Architecture

```
┌──────────────────────────────────────────────────────────────────────┐
│                        signalr-spec CLI                             │
│                                                                      │
│  init    → scaffold a signalr-spec.yaml + hub template              │
│  report  → analyze existing hub DLL, emit schema                    │
│  validate→ check schema for contradictions + lint errors            │
│  diff    → compare two schema versions, show breaking changes       │
│  gen     → emit typed clients (csharp, ts, rust, go)               │
│  fuzz    → connect to a live hub + test schema conformance          │
│  proxy   → inject runtime validation into existing ASP.NET pipeline  │
└──────────────────────────────────────────────────────────────────────┘

┌──────────────────────────────────────────────────────────────────────┐
│                       Component Architecture                         │
│                                                                      │
│  ┌──────────────────────┐    ┌──────────────────────────┐           │
│  │ SchemaGenerator      │    │ SchemaVerifier            │           │
│  │ (source generator)   │───▶│ (contradiction detector)  │           │
│  │ - Roslyn source gen  │    │ - reachability analysis   │           │
│  │ - IL reflection fall │    │ - transport linting       │           │
│  └──────────────────────┘    └──────────────────────────┘           │
│          │                              │                            │
│          ▼                              ▼                            │
│  ┌─────────────────────────────────────────────────────┐             │
│  │               RealtimeSchema (canonical model)       │             │
│  │  - Method shapes  - Stream types  - Reconnect state │             │
│  │  - Auth matrix    - Error catalog - Transport gates │             │
│  └─────────────────────────────────────────────────────┘             │
│          │                    │            │                         │
│          ▼                    ▼            ▼                         │
│  ┌──────────────┐   ┌──────────────┐  ┌──────────┐                 │
│  │ CodeGen      │   │ Fuzzer       │  │ Proxy    │                 │
│  │ (multi-lang) │   │ (live test)  │  │ (intrcpt)│                 │
│  └──────────────┘   └──────────────┘  └──────────┘                 │
└──────────────────────────────────────────────────────────────────────┘
```

### 6. Component Deep Dives

#### 6.1 SchemaGenerator

- **Primary:** Roslyn incremental source generator that reads `[Hub]`, `[Authorize]`, `[HubFilter]`, `HubCallerContext` usage, method return types (`Task`, `IAsyncEnumerable<T>`, `ChannelReader<T>`, `Stream`), and parameter shapes.
- **Secondary:** IL-based scanner for pre-compiled hub assemblies (for languages without source generators).
- **Output:** `signalr-spec.yaml` OR a typed `HubContract` object in the canonical model.

**Hard problem:** Detecting streaming. `IAsyncEnumerable<T>` return → `streamOut`. `IAsyncEnumerable<T>` first parameter → `streamIn`. `ChannelReader<T>` return → `streamOut` with backpressure. But a custom `HubFilter` can wrap and transform streams — the generator must detect this and either error or annotate.

#### 6.2 SchemaVerifier

Checks a `RealtimeSchema` for internal contradictions:

| Check | What It Detects |
|---|---|
| `reconnectState: true` but method uses transient DI scoped services | State that dies on reconnect |
| `streamBidi` with transport list excluding WebSockets | Impossible transport-capability pair |
| Error schema references error not in catalog | Dead reference |
| Auth declared at hub level but method omits `[AllowAnonymous]` | Unintentional auth gap |
| `streamOut` with `backpressure: none` but no flow control on server | Server will OOM on flood |

#### 6.3 CodeGen

Generates typed clients that mirror the schema exactly, not just the current hub shape. Each language gets:

- Named method wrappers with typed params
- Stream-aware return types (`IAsyncEnumerable<T>`, `Observable<T>`, `Future<T>` depending on language)
- Error type generation — each error code becomes a typed exception/result variant
- Reconnection-aware wrapper — the client reconnects automatically and replays subscriptions per schema

**Hard problem:** The generated client must match the schema's *reconnection semantics*. If the schema says `hubSubscriptions: true` but the generated client does not re-subscribe on reconnect, the client is wrong. The generator must emit reconnection logic that conforms to the schema declaration.

#### 6.4 RealtimeFuzzer

Connects to a live hub and sends messages that are:

- **Schema-conformant but timing- or ordering-hostile:** reconnect mid-stream, open N streams simultaneously, send faster than declared `maxRate`
- **Schema-valid but semantically wrong:** empty strings for `[Required]` fields, Unicode normalization attacks, oversized payloads at declared max size
- **Schema-invalid but syntactically valid:** messages with extra fields, wrong types, unknown method names

**Key metric:** Does the server respond with the *correct error frame* as declared in the schema? If the schema says a bad `roomId` returns `InvalidRoom` but the server responds with a generic `HubException`, the implementation is non-conformant.

#### 6.5 Runtime Proxy

An ASP.NET Core middleware / HubFilter that:

1. Loads the schema at startup
2. Intercepts every hub invocation and validates messages against the schema *in flight*
3. Logs structured violations with enough context to replay the offending message
4. Optionally blocks non-conformant messages (opt-in enforcement mode)

**Hard problem:** Performance. Validating every message against a YAML schema on every hub call adds latency. The proxy must pre-compile the schema into expression trees or generated validators at startup.

### 7. Schema Versioning & Diffing

Breaking changes are defined as:

| Change | Severity |
|---|---|
| Remove a method | breaking |
| Change stream direction (invoke → streamOut) | breaking |
| Add a required input field | breaking |
| Add an error code to an existing method | additive |
| Add an optional input field | additive |
| Remove an error code | breaking (clients handle it) |
| Change reconnect strategy from automatic to manual | breaking |

### 8. CLI Command Reference

```
signalr-spec init [--name ChatHub] [--transport websockets,sse]
  Scaffold a signalr-spec.yaml + starter hub

signalr-spec report --assembly path/to/hub.dll [--output schema.yaml]
  Reverse-engineer a compiled hub into a schema

signalr-spec validate [--schema schema.yaml] [--hub path/to/hub.dll]
  Lint the schema for contradictions; optionally verify against compiled hub

signalr-spec diff --left old.yaml --right new.yaml
  Emit a structured diff with breaking-change flags

signalr-spec gen --schema schema.yaml --lang csharp|ts|rust|go [--output ./clients]
  Generate typed client SDK

signalr-spec fuzz --schema schema.yaml --url wss://localhost:5000/hub [--rate 100/s] [--duration 60s]
  Run schema-conformance fuzzer against live hub

signalr-spec proxy [--schema schema.yaml] [--mode validate|enforce]
  Inject runtime validation middleware into ASP.NET pipeline
```

### 9. Non-Goals (v1)

- **Protocol-agnosticism beyond SignalR:** WebSocket support is via SignalR's transport layer; raw WebSocket endpoints are not a v1 target
- **Automatic client disconnect detection:** The schema documents reconnection but the toolchain does not fix server-side state leaks
- **Load testing:** The fuzzer checks conformance, not throughput; use k6/bombardier for that
- **Runtime code generation in client languages:** Generated clients are static; no JIT schema loading

### 10. Success Metrics

| Metric | Target |
|---|---|
| Schema generated from a 20-method hub in <2s | CI check pass |
| Verifier catches all 7 contradiction types | 100% precision, >90% recall |
| Generated TypeScript client has zero `any` types | 100% typed |
| Fuzzer detects schema non-conformance in <30s | Integration gate |
| Proxy adds <1ms p50 latency per invocation | Production-ready |

### 11. Future Work (v2+)

- **Full AsyncAPI compatibility layer** — emit AsyncAPI 3.0 spec alongside signalr-spec schema
- **Schema registry** — centralized hub for versioned schemas with diff approval workflows
- **VS Code extension** — in-editor schema preview, validation, and client snippet generation
- **gRPC bidirectional streaming support** — adapt the stream model for gRPC duplex streaming
- **Live schema discovery from SignalR `/_negotiate` endpoint** — one command to fully document any running hub

### 12. License

MIT — open source from day one.
