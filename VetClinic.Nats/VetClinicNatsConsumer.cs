using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;
using System.Text.Json;
using VetClinic.Application.Contracts.Appointments;

namespace VetClinic.Nats;

/// <summary>
/// Фоновый подписчик NATS JetStream, сохраняющий сгенерированные приёмные листы в базу данных
/// </summary>
/// <param name="jscontext"></param>
/// <param name="configuration"></param>
/// <param name="scopeFactory"></param>
/// <param name="logger"></param>
public class VetClinicNatsConsumer(
    INatsJSContext jscontext,
    IConfiguration configuration,
    IServiceScopeFactory scopeFactory,
    ILogger<VetClinicNatsConsumer> logger) : BackgroundService
{
    private readonly string _streamName = configuration.GetSection("Nats")["StreamName"]
        ?? throw new KeyNotFoundException("StreamName section of Nats is missing");

    private readonly string _subjectName = configuration.GetSection("Nats")["SubjectName"]
        ?? throw new KeyNotFoundException("SubjectName section of Nats is missing");

    private readonly string _consumerName = configuration.GetSection("Nats")["ConsumerName"]
        ?? "vetclinic-api-consumer";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var stream = await jscontext.CreateOrUpdateStreamAsync(
            new StreamConfig(_streamName, [_subjectName]),
            stoppingToken);

        var consumer = await stream.CreateOrUpdateConsumerAsync(
            new ConsumerConfig(_consumerName)
            {
                AckPolicy = ConsumerConfigAckPolicy.Explicit
            },
            stoppingToken);

        logger.LogInformation("Подписчик JetStream '{Consumer}' запущен для стрима '{Stream}' ({Subject})",
            _consumerName, _streamName, _subjectName);

        await foreach (var msg in consumer.ConsumeAsync<byte[]>(cancellationToken: stoppingToken))
        {
            if (msg.Data is null)
            {
                await msg.AckAsync(cancellationToken: stoppingToken);
                continue;
            }

            try
            {
                var batch = JsonSerializer.Deserialize<List<AppointmentCreateUpdateDto>>(msg.Data);
                if (batch is { Count: > 0 })
                {
                    using var scope = scopeFactory.CreateScope();
                    var appointmentService = scope.ServiceProvider.GetRequiredService<IAppointmentService>();

                    foreach (var dto in batch)
                    {
                        await appointmentService.Create(dto);
                    }

                    logger.LogInformation("Успешно сохранено {Count} приёмных листов из JetStream в БД", batch.Count);
                }

                await msg.AckAsync(cancellationToken: stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Ошибка при сохранении пачки приёмных листов из JetStream");
                await msg.NakAsync(cancellationToken: stoppingToken);
            }
        }
    }
}