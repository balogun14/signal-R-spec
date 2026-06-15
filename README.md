# signalr-spec

Contract-first toolchain for SignalR and WebSocket APIs.

OpenAPI gave REST a contract. signalr-spec gives realtime the same — a machine-readable schema format, code-first generator, contract verifier, fuzzer, and runtime proxy that enforce bidirectional streaming contracts with the same rigor Swagger brought to CRUD.

## The Problem

Realtime APIs lack standardized contracts:
- **No diffing** between hub versions
- **No typed clients** — every client is hand-maintained
- **No conformance testing** for reconnection, stream direction, or backpressure
- **No transport-aware linting** — SSE vs WebSockets vs Long Polling have different capabilities
- **No discovery** — new team members read hub source to understand the API surface

## The Toolchain

```
signalr-spec init      Scaffold a schema + hub template
signalr-spec report    Reverse-engineer a hub DLL into a schema
signalr-spec validate  Lint schema for contradictions
signalr-spec diff      Compare schema versions (breaking changes)
signalr-spec gen       Generate typed clients (C#, TypeScript, Rust, Go)
signalr-spec fuzz      Live schema-conformance fuzzer
signalr-spec proxy     Runtime validation middleware
```

## Quick Start

```bash
# Install the CLI
dotnet tool install -g SignalrSpec.Cli

# Scaffold a new hub with schema
signalr-spec init --name ChatHub --transport websockets,sse

# Generate a schema from an existing hub assembly
signalr-spec report --assembly bin/Release/MyApp.Hubs.dll

# Validate the schema for contradictions
signalr-spec validate --schema signalr-spec.yaml

# Generate typed clients
signalr-spec gen --schema signalr-spec.yaml --lang typescript --out ./clients

# Fuzz a live hub for conformance
signalr-spec fuzz --schema signalr-spec.yaml --url wss://localhost:5000/chat
```

## Schema Example

```yaml
hub: ChatHub
protocol: json

methods:
  SendMessage:
    in:
      roomId: string
      message: string
    direction: invoke
    auth: [Authenticated]
    errors:
      - RateLimit(RetryAfter: int)
      - InvalidRoom

  JoinRoom:
    in:
      roomId: string
    out:
      type: stream
      items: MessageEvent[]
    direction: streamOut
    auth: [Authenticated]
    reconnectState: true
```

## License

MIT
