using VetClinic.Application.Contracts.Appointments;

namespace VetClinic.Generator.Services;

public interface IProducerService
{
    public Task SendBatchAsync(List<AppointmentCreateUpdateDto> items, CancellationToken cancellationToken = default);
}