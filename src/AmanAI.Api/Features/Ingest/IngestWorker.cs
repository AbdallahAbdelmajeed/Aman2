using System.Threading.Channels;
using AmanAI.Api.Common.Options;
using Microsoft.Extensions.Options;

namespace AmanAI.Api.Features.Ingest;

/// <summary>
/// Drains the ingest queue in batches and hands each batch to a scoped processor.
/// On shutdown it finishes the batch in flight and empties the channel, so a restart does
/// not silently drop the pings that were already accepted from the device.
/// </summary>
public class IngestWorker : BackgroundService
{
    private readonly IIngestQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<IngestOptions> _options;
    private readonly ILogger<IngestWorker> _logger;

    public IngestWorker(
        IIngestQueue queue,
        IServiceScopeFactory scopeFactory,
        IOptions<IngestOptions> options,
        ILogger<IngestWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var batchSize = Math.Clamp(_options.Value.BatchSize, 1, 1000);
        var window = TimeSpan.FromSeconds(Math.Clamp(_options.Value.BatchWindowSeconds, 1, 30));
        var buffer = new List<IngestPoint>(batchSize);

        while (!stoppingToken.IsCancellationRequested)
        {
            IngestPoint first;
            try
            {
                first = await _queue.Reader.ReadAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ChannelClosedException)
            {
                break;
            }

            buffer.Clear();
            buffer.Add(first);

            using var windowCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            windowCts.CancelAfter(window);

            while (buffer.Count < batchSize)
            {
                try
                {
                    if (!await _queue.Reader.WaitToReadAsync(windowCts.Token))
                    {
                        break;
                    }

                    while (buffer.Count < batchSize && _queue.Reader.TryRead(out var point))
                    {
                        buffer.Add(point);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            await ProcessAsync(buffer.ToArray(), stoppingToken);
        }

        await DrainAsync();
    }

    private async Task DrainAsync()
    {
        var remaining = new List<IngestPoint>();

        while (_queue.Reader.TryRead(out var point))
        {
            remaining.Add(point);
        }

        if (remaining.Count == 0)
        {
            return;
        }

        _logger.LogInformation("Draining {Count} buffered ingest point(s) before shutdown", remaining.Count);

        // CancellationToken.None on purpose: the host is stopping, but these points were
        // already acknowledged to the device and are worth finishing.
        foreach (var chunk in remaining.Chunk(Math.Clamp(_options.Value.BatchSize, 1, 1000)))
        {
            await ProcessAsync(chunk, CancellationToken.None);
        }
    }

    private async Task ProcessAsync(IReadOnlyList<IngestPoint> batch, CancellationToken stoppingToken)
    {
        if (batch.Count == 0)
        {
            return;
        }

        try
        {
            await InvokeProcessorAsync(batch, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is shutting down mid-batch. Finish this batch rather than losing it.
            _logger.LogInformation(
                "Ingest batch of {Count} point(s) interrupted by shutdown; completing it", batch.Count);

            await InvokeProcessorAsync(batch, CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception,
                "Failed to process an ingest batch of {Count} points", batch.Count);
        }
    }

    private async Task InvokeProcessorAsync(
        IReadOnlyList<IngestPoint> batch,
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var processor = scope.ServiceProvider.GetRequiredService<IngestBatchProcessor>();
        await processor.ProcessAsync(batch, cancellationToken);
    }
}
