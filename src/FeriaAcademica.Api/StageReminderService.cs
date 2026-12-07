using FeriaAcademica.Application.Features.Notifications.Commands.NotifyClosingStages;
using Mediator;

namespace FeriaAcademica.Api;

/// <summary>Looks for stages about to close every 15 minutes.</summary>
// shortcut: assumes a single API instance (as the realtime hub does); with several, two could send the same notice.
internal sealed class StageReminderService(IServiceScopeFactory scopes, ILogger<StageReminderService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new NotifyClosingStagesCommand(), stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "The stage closing notices could not be sent.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
