using System.Threading.Channels;
using AmanAI.Api.Common.Options;
using Microsoft.Extensions.Options;

namespace AmanAI.Api.Features.Ingest;

public interface IIngestQueue
{
    ValueTask<bool> EnqueueAsync(IngestPoint point, CancellationToken cancellationToken);
    ChannelReader<IngestPoint> Reader { get; }
}

/// <summary>
/// In-memory, bounded queue for location pings. SOS never goes through this queue.
/// </summary>
public class IngestQueue : IIngestQueue
{
    private readonly Channel<IngestPoint> _channel;

    public IngestQueue(IOptions<IngestOptions> options)
    {
        var capacity = Math.Max(100, options.Value.Capacity);

        _channel = Channel.CreateBounded<IngestPoint>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
    }

    public ChannelReader<IngestPoint> Reader => _channel.Reader;

    public async ValueTask<bool> EnqueueAsync(IngestPoint point, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(500));

        try
        {
            await _channel.Writer.WriteAsync(point, timeout.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
