# Schema Specification (v1.0)

The signalr-spec schema is a YAML-based contract format for realtime hubs.

## Top-Level Fields

```yaml
hub: string               # Required. Hub class name
protocol: json|messagepack|binary  # Optional. Default: json
transport: [websockets, sse, longpolling]  # Optional. Default: [websockets]

reconnect:                # Optional. Reconnection semantics
  strategy: automatic|manual|disabled
  statePreservation:
    hubSubscriptions: bool
    callbacks: bool
    connectionScopedData: string?
  timeout: duration       # e.g., "30s"
  maxRetries: int

errors:                   # Optional. Error catalog
  ErrorName:
    description: string
    fields:
      fieldName:
        type: string|integer|number|boolean|array
        description: string

methods:                  # Required. Method definitions
  MethodName:
    description: string
    direction: invoke|streamIn|streamOut|streamBidi
    in:
      paramName: type|object-syntax
    out:
      type: stream         # for streamOut / streamBidi
      items: type
      terminal: bool
    auth: [policy-name]
    reconnectState: bool
    backpressure:
      strategy: drop|buffer(n)|reject|none
      maxRate: int         # messages per second
    errors: [ErrorName]
    tags: [string]
```

## Stream Directions

| `direction` | `in` semantics | `out` semantics | Client API |
|---|---|---|---|
| `invoke` | Fixed object | Fixed object or void | `hub.Invoke(...)` |
| `streamIn` | Stream from client | Fixed response | `hub.StreamIn(stream, ...)` |
| `streamOut` | Fixed params | Stream to client | `hub.Stream(...)` |
| `streamBidi` | Bidirectional | Bidirectional | `hub.Bidi(...)` |

## Transport Capabilities Matrix

| Feature | WebSockets | SSE | LongPolling |
|---|---|---|---|
| Client→Server stream | ✅ | ❌ | ✅ |
| Server→Client stream | ✅ | ✅ | ❌ |
| Bidirectional | ✅ | ❌ | ❌ |

## Breaking Changes

| Change | Severity |
|---|---|
| Remove method | Breaking |
| Change `direction` | Breaking |
| Add required `in` field | Breaking |
| Remove error code | Breaking |
| `reconnectState: true` → `false` | Breaking |
| Add optional `in` field | Additive |
| Add error code | Additive |
| Add `reconnectState: true` | Additive |

## Contradiction Codes

| Code | Meaning |
|---|---|
| `TRANSPORT_BIDI_UNSUPPORTED` | streamBidi without WebSockets transport |
| `TRANSPORT_SSE_NO_CLIENT_STREAM` | Client streaming with SSE in transport list |
| `TRANSPORT_LONGPOLL_NO_SERVER_STREAM` | Server streaming with LongPolling in transport list |
| `RECONNECT_STREAMIN_STATE` | reconnectState: true on streamIn method |
| `RECONNECT_AUTH_MISMATCH` | reconnectState method without auth |
| `RECONNECT_SUBSCRIPTION_ORPHAN` | hubSubscriptions: true but no methods declare reconnectState |
| `ERROR_REFERENCE_MISSING` | Method references undeclared error |
| `AUTH_GAP` | Method without auth under hub-level auth |
| `AUTH_RECONNECT_STALE` | Auth-required method with reconnectState but no token survival |
| `BACKPRESSURE_UNSPECIFIED` | Client streaming without backpressure strategy |
| `BACKPRESSURE_IRRELEVANT` | Backpressure declared on non-streaming method |
| `BACKPRESSURE_DROP_NOLIMIT` | Drop strategy without maxRate |
| `STREAMOUT_MISSING_OUTPUT` | streamOut without outputStream |
| `STREAMIN_MISSING_INPUT` | streamIn without inputStream |
| `STREAMBIDI_MISSING_STREAM` | streamBidi missing one or both stream definitions |
| `INVOKE_UNEXPECTED_STREAM` | Invoke method with stream schemas |
| `INVOKE_NO_PARAMS` | Invoke method with zero parameters |
| `PARAM_TYPE_UNKNOWN` | Unresolved parameter type |
