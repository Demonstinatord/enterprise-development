using NATS.Client.Core;

namespace VetClinic.Generator.Host;
/// <summary>
/// Обработчик входящих запросов на генерацию данных
/// </summary>
/// <param name="connection">Подключение к </param>
/// <param name="scopeFactory"></param>
/// <param name="configuration"></param>
/// <param name="logger"></param>
public class GeneratorCommandWorker(
    INatsConnection connection,
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<GeneratorCommandWorker> logger) : BackgroundService
{
    private readonly string _requestSubject = configuration.GetSection("Nats")["RequestSubject"]
        ?? "vetclinic.appointments.generate";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Ожидание команд генерации из API по теме {Subject}...", _requestSubject);

        await foreach (var msg in connection.SubscribeAsync<int>(_requestSubject, cancellationToken: stoppingToken))
        {
            var count = msg.Data > 0 ? msg.Data : 5;
            logger.LogInformation("Получена команда от API сгенерировать {Count} записей", count);

            using var scope = scopeFactory.CreateScope();
            var generatorService = scope.ServiceProvider.GetRequiredService<GeneratorService>();

            await generatorService.GenerateAndSendAsync(count, stoppingToken);
        }
    }
}