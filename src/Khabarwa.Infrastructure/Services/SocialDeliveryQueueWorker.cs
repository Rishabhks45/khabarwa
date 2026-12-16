using Khabarwa.Application.Contracts.Social;
using Khabarwa.Application.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Khabarwa.Infrastructure.Services;

public sealed class SocialDeliveryQueueSignal
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    public void Notify()
    {
        try
        {
            if (_signal.CurrentCount == 0)
                _signal.Release();
        }
        catch (SemaphoreFullException)
        {
        }
    }

    public async Task WaitAsync(TimeSpan timeout, CancellationToken ct)
    {
        try
        {
            await _signal.WaitAsync(timeout, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
    }
}

public sealed class SocialDeliveryQueueWorker(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    SocialDeliveryQueueSignal signal,
    ILogger<SocialDeliveryQueueWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection")))
            return;

        // Allow Kestrel startup to complete before picking up persisted Queued rows.
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var social = scope.ServiceProvider.GetRequiredService<ISocialPublishingService>();
                    var outcome = await social.ProcessNextQueuedAsync(stoppingToken);
                    if (outcome == SocialQueueStepOutcome.Idle)
                        break;
                    if (outcome == SocialQueueStepOutcome.PausedOnAccountError)
                        await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                    else
                        // Pace consecutive Meta Graph API posts to avoid #368 burst-spam throttling.
                        await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Social delivery background queue pass failed; retrying.");
            }

            try
            {
                await signal.WaitAsync(TimeSpan.FromSeconds(5), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
