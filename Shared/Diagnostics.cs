namespace Portfolio;

public record LogEntry(long Time,string Source,string Kind,string[] Values)
{
    public static LogEntry Now(string source,string kind,params string[] values) =>
        new(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),source,kind,values);
}

public sealed class ExchangeFailure(string source,string detail) : Exception(detail)
{
    public string Endpoint { get; }=source;
    public string Description => Endpoint+" · "+Message;
}
