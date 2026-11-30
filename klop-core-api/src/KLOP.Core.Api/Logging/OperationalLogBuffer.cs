using System.Threading.Channels;
using KLOP.Core.Application.Interfaces;
using KLOP.Core.Domain.Entities;

namespace KLOP.Core.Api.Logging;

public sealed class OperationalLogBuffer(IServiceScopeFactory serviceScopeFactory)
    : IOperationalLogSink, IHostedService, IDisposable
{
    private const int Capacity = 512;
    private readonly Channel<ApplicationLogEntry> _channel = Channel.CreateBounded<ApplicationLogEntry>(
        new BoundedChannelOptions(Capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
    private CancellationTokenSource? _abort;
    private Task? _processor;
    private int _disposed;

    public long DroppedCount => Interlocked.Read(ref _droppedCount);
    private long _droppedCount;

    public bool TryWrite(ApplicationLogEntry logEntry)
    {
        if (_channel.Writer.TryWrite(logEntry))
        {
            return true;
        }

        Interlocked.Increment(ref _droppedCount);
        return false;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _abort = new CancellationTokenSource();
        _processor = ProcessAsync(_abort.Token);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _channel.Writer.TryComplete();
        if (_processor is null)
        {
            return;
        }

        try
        {
            await _processor.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _abort?.Cancel();
            try
            {
                await _processor;
            }
            catch (OperationCanceledException) when (_abort?.IsCancellationRequested == true)
            {
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _abort?.Cancel();
        _abort?.Dispose();
    }

    private async Task ProcessAsync(CancellationToken cancellationToken)
    {
        await foreach (var logEntry in _channel.Reader.ReadAllAsync(cancellationToken))
        {
            try
            {
                await using var scope = serviceScopeFactory.CreateAsyncScope();
                var repository = scope.ServiceProvider.GetRequiredService<IApplicationLogRepository>();
                await repository.InsertAsync(logEntry, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch
            {
                Interlocked.Increment(ref _droppedCount);
            }
        }
    }
}
