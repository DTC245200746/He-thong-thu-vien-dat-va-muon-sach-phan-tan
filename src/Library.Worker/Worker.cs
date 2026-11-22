using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Library.Worker;

public class Worker(ILogger<Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Library reservation worker is ready. Message consumption will be added in week 3.");
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}
