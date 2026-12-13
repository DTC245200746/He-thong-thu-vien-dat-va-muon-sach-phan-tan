using System.Text.Json;
using Library.Contracts;
using Library.Infrastructure.Data;
using Library.Infrastructure.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Library.Worker;

public sealed class Worker(
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitMqOptions> options,
    ILogger<Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        var factory = new ConnectionFactory
        {
            HostName = settings.HostName,
            Port = settings.Port,
            UserName = settings.UserName,
            Password = settings.Password,
            AutomaticRecoveryEnabled = true,
            ClientProvidedName = "library-worker:reservation-consumer"
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = await factory.CreateConnectionAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
                await RabbitMqTopology.DeclareAsync(channel, settings, stoppingToken);
                await channel.BasicQosAsync(0, 1, false, stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, delivery) =>
                    await HandleDeliveryAsync(channel, delivery, stoppingToken);

                await channel.BasicConsumeAsync(
                    queue: settings.QueueName,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);

                logger.LogInformation("Consuming reservation requests from {QueueName}", settings.QueueName);
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Reservation consumer could not connect; retrying in 5 seconds");
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    private async Task HandleDeliveryAsync(
        IChannel channel,
        BasicDeliverEventArgs delivery,
        CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "Received reservation request message {MessageId} from {QueueName}",
            delivery.BasicProperties.MessageId,
            delivery.RoutingKey);

        ReservationRequestedMessage? message;
        try
        {
            message = JsonSerializer.Deserialize<ReservationRequestedMessage>(delivery.Body.ToArray());
            if (message is null || message.ReservationId == Guid.Empty || message.BookId == Guid.Empty || message.UserId == Guid.Empty)
            {
                throw new JsonException("Reservation message is missing required identifiers.");
            }
        }
        catch (JsonException exception)
        {
            logger.LogError(exception, "Rejecting invalid reservation message {MessageId}", delivery.BasicProperties.MessageId);
            await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, cancellationToken: stoppingToken);
            return;
        }

        logger.LogInformation(
            "Handling reservation {ReservationId} with correlation {CorrelationId}",
            message.ReservationId,
            message.CorrelationId);

        try
        {
            await ProcessReservationAsync(message, stoppingToken);
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Closing the channel returns the unacknowledged message to the durable queue.
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Failed to process reservation {ReservationId} with correlation {CorrelationId}; message will be retried",
                message.ReservationId,
                message.CorrelationId);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, cancellationToken: stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Closing the channel returns the unacknowledged message to the durable queue.
            }
        }
    }

    private async Task ProcessReservationAsync(ReservationRequestedMessage message, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Lock the reservation so a redelivered message cannot decrement inventory twice.
        var reservation = await db.Reservations
            .FromSqlInterpolated($"SELECT * FROM \"Reservations\" WHERE \"Id\" = {message.ReservationId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        if (reservation is null)
        {
            logger.LogWarning(
                "Reservation {ReservationId} with correlation {CorrelationId} no longer exists; acknowledging message",
                message.ReservationId,
                message.CorrelationId);
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        if (reservation.Status != ReservationStatus.Pending.ToString())
        {
            logger.LogInformation(
                "Reservation {ReservationId} with correlation {CorrelationId} is already {Status}; duplicate message ignored",
                reservation.Id,
                message.CorrelationId,
                reservation.Status);
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        if (reservation.UserId != message.UserId || reservation.BookId != message.BookId)
        {
            reservation.Status = ReservationStatus.Rejected.ToString();
            reservation.DecisionReason = "Thông tin yêu cầu không khớp với dữ liệu đã lưu.";
        }
        else
        {
            var copiesReserved = await db.Books
                .Where(book => book.Id == reservation.BookId && book.AvailableCopies > 0)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(book => book.AvailableCopies, book => book.AvailableCopies - 1),
                    cancellationToken);

            if (copiesReserved == 1)
            {
                reservation.Status = ReservationStatus.Reserved.ToString();
                reservation.DecisionReason = null;
            }
            else
            {
                reservation.Status = ReservationStatus.Rejected.ToString();
                reservation.DecisionReason = "Sách hiện không còn bản khả dụng.";
            }
        }

        reservation.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation(
            "Reservation {ReservationId} processed with status {Status} and correlation {CorrelationId}",
            reservation.Id,
            reservation.Status,
            message.CorrelationId);
    }
}
