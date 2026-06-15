# Getting Started

## Installation

```bash
dotnet tool install -g SignalrSpec.Cli
```

Verify:

```bash
signalr-spec --help
```

## Workflows

### Schema-first design

1. Write a `signalr-spec.yaml`:

```yaml
hub: ChatHub
protocol: json
transport: [websockets, sse]

methods:
  SendMessage:
    in:
      roomId: string
      message: string
    direction: invoke
```

2. Validate:

```bash
signalr-spec validate --schema signalr-spec.yaml
```

3. Generate typed client:

```bash
signalr-spec gen --schema signalr-spec.yaml --lang typescript --out ./src/clients
```

### Code-first (existing hub)

1. Build your hub project:

```bash
dotnet build
```

2. Generate schema from assembly:

```bash
signalr-spec report --assembly bin/Release/MyApp.Hubs.dll --output signalr-spec.yaml
```

3. Validate for contradictions:

```bash
signalr-spec validate --schema signalr-spec.yaml
```

### Schema evolution

```bash
# Compare two versions
signalr-spec diff --left v1.yaml --right v2.yaml
```

### Live fuzzing

```bash
# Start your app, then
signalr-spec fuzz --schema signalr-spec.yaml --url wss://localhost:5000/hubs/chat --rate 50 --duration 60
```

### Runtime validation

Add to your `Program.cs`:

```cs
builder.Services.AddSignalrSpecValidation(schema, ValidationMode.Log);
```
