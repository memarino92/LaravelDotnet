using Amazon.SQS;
using Amazon.SQS.Model;

namespace LaravelDotnet.Queue;

/// <summary>An HTTP-successful SQS batch response that rejected one or more entries.</summary>
public sealed class SqsBatchException : AmazonSQSException
{
    public SendMessageBatchResponse Result { get; }
    public string? ServiceMessage { get; }
    public SqsBatchException(SendMessageBatchResponse result, int messageCount) : base(Describe(result, messageCount))
    {
        Result = result; ErrorCode = result.Failed[0].Code; ServiceMessage = result.Failed[0].Message; StatusCode = result.HttpStatusCode;
    }
    private static string Describe(SendMessageBatchResponse result, int messageCount)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Failed is not { Count: > 0 } failures) throw new ArgumentException("The batch response contains no failed entries.", nameof(result));
        return $"SQS SendMessageBatch rejected [{failures.Count}] of [{messageCount}] messages. First failure [{failures[0].Code ?? "Unknown"}]: {failures[0].Message ?? ""}";
    }
}
