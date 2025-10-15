using SignalrSpec.Abstractions;

namespace SignalrSpec.SchemaVerifier;

public sealed class ContractVerifier
{
    public IReadOnlyList<SchemaContradiction> Verify(RealtimeSchema schema)
    {
        var contradictions = new List<SchemaContradiction>();

        VerifyTransports(schema, contradictions);
        VerifyReconnectState(schema, contradictions);
        VerifyErrorReferences(schema, contradictions);
        VerifyAuthConsistency(schema, contradictions);
        VerifyBackpressure(schema, contradictions);
        VerifyStreamDirections(schema, contradictions);
        VerifyMethodParameters(schema, contradictions);

        return contradictions;
    }

    private static void VerifyTransports(RealtimeSchema schema, List<SchemaContradiction> result)
    {
        var transports = schema.Transports;

        foreach (var (methodName, method) in schema.Methods)
        {
            if (method.Direction == StreamDirection.StreamBidi)
            {
                if (!transports.HasFlag(HubTransport.WebSockets))
                {
                    result.Add(new SchemaContradiction
                    {
                        Code = "TRANSPORT_BIDI_UNSUPPORTED",
                        Message = $"Method '{methodName}' uses streamBidi but transport list excludes WebSockets — only WebSockets support bidirectional streaming.",
                        MethodName = methodName,
                        Severity = ContradictionSeverity.Error
                    });
                }
            }

            if (method.Direction is StreamDirection.StreamIn or StreamDirection.StreamBidi)
            {
                var hasSse = transports.HasFlag(HubTransport.ServerSentEvents);
                if (hasSse)
                {
                    result.Add(new SchemaContradiction
                    {
                        Code = "TRANSPORT_SSE_NO_CLIENT_STREAM",
                        Message = $"Method '{methodName}' declares client-to-server streaming but transport list includes SSE — SSE cannot send client-to-server messages after initial handshake.",
                        MethodName = methodName,
                        Severity = ContradictionSeverity.Warning
                    });
                }
            }

            if (method.Direction is StreamDirection.StreamOut)
            {
                var hasLongPolling = transports.HasFlag(HubTransport.LongPolling);
                if (hasLongPolling)
                {
                    result.Add(new SchemaContradiction
                    {
                        Code = "TRANSPORT_LONGPOLL_NO_SERVER_STREAM",
                        Message = $"Method '{methodName}' declares server-to-client streaming but transport list includes LongPolling — LongPolling cannot push server messages.",
                        MethodName = methodName,
                        Severity = ContradictionSeverity.Warning
                    });
                }
            }
        }
    }

    private static void VerifyReconnectState(RealtimeSchema schema, List<SchemaContradiction> result)
    {
        if (schema.Reconnect.Strategy == ReconnectStrategy.Disabled)
            return;

        foreach (var (methodName, method) in schema.Methods)
        {
            if (!method.ReconnectState) continue;

            if (method.Direction == StreamDirection.StreamIn)
            {
                result.Add(new SchemaContradiction
                {
                    Code = "RECONNECT_STREAMIN_STATE",
                    Message = $"Method '{methodName}' declares reconnectState: true but is a streamIn — client stream state cannot be preserved on reconnect because the client-side stream is gone.",
                    MethodName = methodName,
                    Severity = ContradictionSeverity.Error
                });
            }

            if (method.AuthPolicies.Count == 0 && schema.GlobalAuthPolicies.Count > 0)
            {
                result.Add(new SchemaContradiction
                {
                    Code = "RECONNECT_AUTH_MISMATCH",
                    Message = $"Method '{methodName}' declares reconnectState: true but has no auth requirement — reconnected connections may bypass auth configured at hub level.",
                    MethodName = methodName,
                    Severity = ContradictionSeverity.Warning
                });
            }
        }

        if (schema.Reconnect.HubSubscriptions && schema.Methods.Values.All(m => !m.ReconnectState))
        {
            result.Add(new SchemaContradiction
            {
                Code = "RECONNECT_SUBSCRIPTION_ORPHAN",
                Message = "Schema declares hubSubscriptions: true but no methods have reconnectState: true — subscriptions will be remembered but never re-established.",
                Severity = ContradictionSeverity.Warning
            });
        }
    }

    private static void VerifyErrorReferences(RealtimeSchema schema, List<SchemaContradiction> result)
    {
        var definedErrors = schema.Errors.Keys.ToHashSet();

        foreach (var (methodName, method) in schema.Methods)
        {
            foreach (var errorCode in method.ErrorCodes)
            {
                if (!definedErrors.Contains(errorCode))
                {
                    result.Add(new SchemaContradiction
                    {
                        Code = "ERROR_REFERENCE_MISSING",
                        Message = $"Method '{methodName}' references error '{errorCode}' but it is not defined in the errors catalog.",
                        MethodName = methodName,
                        ElementPath = $"errors.{errorCode}",
                        Severity = ContradictionSeverity.Error
                    });
                }
            }
        }
    }

    private static void VerifyAuthConsistency(RealtimeSchema schema, List<SchemaContradiction> result)
    {
        bool hubHasAuth = schema.GlobalAuthPolicies.Count > 0;
        var hubHasAllowAnon = false;

        foreach (var (methodName, method) in schema.Methods)
        {
            bool methodHasAuth = method.AuthPolicies.Count > 0;

            if (hubHasAuth && !methodHasAuth && !hubHasAllowAnon)
            {
                result.Add(new SchemaContradiction
                {
                    Code = "AUTH_GAP",
                    Message = $"Method '{methodName}' has no auth policy but hub has global auth — unless [AllowAnonymous] is present, this method may be unintentionally unprotected.",
                    MethodName = methodName,
                    Severity = ContradictionSeverity.Warning
                });
            }

            if (methodHasAuth && method.ReconnectState)
            {
                bool authValidOnReconnect = schema.Reconnect.Callbacks ||
                                            schema.Reconnect.ConnectionScopedData != null;

                if (!authValidOnReconnect)
                {
                    result.Add(new SchemaContradiction
                    {
                        Code = "AUTH_RECONNECT_STALE",
                        Message = $"Method '{methodName}' requires auth and preserves state on reconnect, but the schema does not declare how auth tokens survive reconnect.",
                        MethodName = methodName,
                        Severity = ContradictionSeverity.Warning
                    });
                }
            }
        }
    }

    private static void VerifyBackpressure(RealtimeSchema schema, List<SchemaContradiction> result)
    {
        foreach (var (methodName, method) in schema.Methods)
        {
            bool isClientStreaming = method.Direction is StreamDirection.StreamIn or StreamDirection.StreamBidi;

            if (isClientStreaming && method.Backpressure == BackpressureStrategy.None)
            {
                result.Add(new SchemaContradiction
                {
                    Code = "BACKPRESSURE_UNSPECIFIED",
                    Message = $"Method '{methodName}' accepts client streaming but has no backpressure strategy — server may OOM under client flood.",
                    MethodName = methodName,
                    Severity = ContradictionSeverity.Warning
                });
            }

            if (!isClientStreaming && method.Backpressure != BackpressureStrategy.None)
            {
                result.Add(new SchemaContradiction
                {
                    Code = "BACKPRESSURE_IRRELEVANT",
                    Message = $"Method '{methodName}' declares backpressure but is not a client-streaming method — backpressure is ignored.",
                    MethodName = methodName,
                    Severity = ContradictionSeverity.Info
                });
            }

            if (method.Backpressure == BackpressureStrategy.Drop && method.MaxRatePerSecond is null)
            {
                result.Add(new SchemaContradiction
                {
                    Code = "BACKPRESSURE_DROP_NOLIMIT",
                    Message = $"Method '{methodName}' uses drop backpressure but has no maxRate — drops will be arbitrary.",
                    MethodName = methodName,
                    Severity = ContradictionSeverity.Warning
                });
            }
        }
    }

    private static void VerifyStreamDirections(RealtimeSchema schema, List<SchemaContradiction> result)
    {
        foreach (var (methodName, method) in schema.Methods)
        {
            switch (method.Direction)
            {
                case StreamDirection.StreamOut when method.OutputStream is null:
                    result.Add(new SchemaContradiction
                    {
                        Code = "STREAMOUT_MISSING_OUTPUT",
                        Message = $"Method '{methodName}' declares streamOut but has no outputStream schema defined.",
                        MethodName = methodName,
                        Severity = ContradictionSeverity.Error
                    });
                    break;

                case StreamDirection.StreamIn when method.InputStream is null:
                    result.Add(new SchemaContradiction
                    {
                        Code = "STREAMIN_MISSING_INPUT",
                        Message = $"Method '{methodName}' declares streamIn but has no inputStream schema defined.",
                        MethodName = methodName,
                        Severity = ContradictionSeverity.Error
                    });
                    break;

                case StreamDirection.StreamBidi when method.InputStream is null || method.OutputStream is null:
                    result.Add(new SchemaContradiction
                    {
                        Code = "STREAMBIDI_MISSING_STREAM",
                        Message = $"Method '{methodName}' declares streamBidi but is missing inputStream or outputStream schema.",
                        MethodName = methodName,
                        Severity = ContradictionSeverity.Error
                    });
                    break;

                case StreamDirection.Invoke when method.OutputStream is not null || method.InputStream is not null:
                    result.Add(new SchemaContradiction
                    {
                        Code = "INVOKE_UNEXPECTED_STREAM",
                        Message = $"Method '{methodName}' is an invoke but has stream schemas defined.",
                        MethodName = methodName,
                        Severity = ContradictionSeverity.Error
                    });
                    break;
            }
        }
    }

    private static void VerifyMethodParameters(RealtimeSchema schema, List<SchemaContradiction> result)
    {
        foreach (var (methodName, method) in schema.Methods)
        {
            if (method.InputParameters.Count == 0 && method.Direction == StreamDirection.Invoke)
            {
                result.Add(new SchemaContradiction
                {
                    Code = "INVOKE_NO_PARAMS",
                    Message = $"Method '{methodName}' is an invoke with no input parameters — consider making it a server-to-client stream if it only pushes data.",
                    MethodName = methodName,
                    Severity = ContradictionSeverity.Info
                });
            }

            foreach (var (paramName, paramType) in method.InputParameters)
            {
                if (paramType.Name == "unknown" || string.IsNullOrEmpty(paramType.Name))
                {
                    result.Add(new SchemaContradiction
                    {
                        Code = "PARAM_TYPE_UNKNOWN",
                        Message = $"Parameter '{paramName}' in method '{methodName}' has unresolved type.",
                        MethodName = methodName,
                        ElementPath = $"methods.{methodName}.parameters.{paramName}",
                        Severity = ContradictionSeverity.Error
                    });
                }
            }
        }
    }
}
