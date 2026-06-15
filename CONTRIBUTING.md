# Contributing

## Getting Started

```bash
git clone https://github.com/signalr-spec/signalr-spec.git
cd signalr-spec
dotnet restore
dotnet build
```

## PR Requirements

- All commits must be signed
- Tests must pass: `dotnet test`
- No new warnings: `dotnet build -warnaserror`
- Schema verifier must not regress on the 7 contradiction types

## Design Principles

1. **Contracts over convention** — everything explicit, nothing inferred from runtime behavior
2. **Verifiability** — every claim in a schema must be checkable by at least one tool in the chain
3. **Anti-fragile defaults** — when in doubt, the tool rejects rather than guesses
4. **Streaming is not RPC** — stream types get their own code paths, never forced into invoke patterns

## Project Structure

```
src/SignalrSpec.Abstractions/   Canonical schema model
src/SignalrSpec.SchemaGenerator/ Roslyn source generator + IL scanner
src/SignalrSpec.SchemaVerifier/  Contradiction detection
src/SignalrSpec.CodeGen/         Multi-language client generation
src/SignalrSpec.Fuzzer/          Live conformance fuzzer
src/SignalrSpec.Proxy/           ASP.NET Core validation middleware
src/SignalrSpec.Cli/             CLI entry point
tests/SignalrSpec.Tests/         Unit tests
tests/SignalrSpec.IntegrationTests/ Integration tests with real SignalR server
samples/ChatApp/                 Example schema + hub
```

## Hard Problems We're Solving

- Stream direction inference from `IAsyncEnumerable` / `ChannelReader` / `Stream` patterns
- Reconnection state preservation analysis
- Transport-capability matrix linting
- Schema-contradiction detection (7+ types)
- Backpressure contract modeling
- Differential realtime fuzzing (timing + ordering attacks)

See [PRD.md](PRD.md) for full details.

## Code Style

- Use file-scoped namespaces
- Use primary constructors where natural
- No regions
- XML docs on all public APIs
