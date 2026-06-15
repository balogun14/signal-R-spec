# Architecture

## Design Decisions

### Why YAML and not JSON?
YAML supports comments, multiline strings, and anchors/aliases — useful for documenting schema fields inline and reusing error definitions.

### Why not extend AsyncAPI?
AsyncAPI 3.0 has channels and messages but was designed for pub/sub brokers (Kafka, MQTT), not bidirectional RPC + streaming with reconnection state machines. The primitives don't map cleanly. We do plan a converter to AsyncAPI 3.0 in v2.

### Why a .NET-first toolchain?
SignalR is a .NET library. The source generator needs Roslyn. The proxy needs ASP.NET Core middleware. Non-.NET teams still benefit via the schema-first workflow (write YAML → generate clients).

## Component Coupling

```
signalr-spec init       →  CLI-only (no component deps)
signalr-spec report     →  SchemaGenerator
signalr-spec validate   →  SchemaLoader + ContractVerifier
signalr-spec diff       →  SchemaLoader
signalr-spec gen        →  SchemaLoader + CodeGen
signalr-spec fuzz       →  SchemaLoader + Fuzzer
signalr-spec proxy      →  SchemaLoader configuration (runtime via Proxy component)
```

## Testing Strategy

| Layer | Tools | What |
|---|---|---|
| Unit | xUnit | Contradiction detection (all 18 codes) |
| Unit | xUnit | Code generation output shape |
| Integration | TestServer + xUnit | Fuzzer against real SignalR hub |
| Integration | TestServer + xUnit | Runtime proxy validation |
| End-to-end | ChatApp sample | CLI commands against a real hub |

## Future Architecture (v2)

```
                    ┌─────────────────┐
                    │ Schema Registry  │
                    │ (central hub)    │
                    └────────┬────────┘
                             │
    ┌────────────────────────┼────────────────────────┐
    │                        │                        │
    ▼                        ▼                        ▼
┌──────────┐          ┌──────────┐            ┌──────────┐
│ CLI v1   │          │ VS Code  │            │ CI/CD    │
│ plugins  │          │ Extension│            │ Gate     │
└──────────┘          └──────────┘            └──────────┘
```

- Schema Registry: POST/PUT schemas, diff-approval workflows
- VS Code Extension: in-editor validation, hover docs, snippet gen
- CI/CD Gate: fails a PR if the schema has breaking changes without a version bump
- AsyncAPI Converter: emit AsyncAPI 3.0 from signalr-spec schema
