namespace Library.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "library";
    public string Password { get; set; } = "library_dev";
    public string QueueName { get; set; } = "reservation.requested";
    public string DeadLetterQueueName { get; set; } = "reservation.dead-letter";
}
