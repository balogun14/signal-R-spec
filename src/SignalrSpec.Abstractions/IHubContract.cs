namespace SignalrSpec.Abstractions;

public interface IHubContract
{
    string HubName { get; }
    RealtimeSchema GetSchema();
}
