using System.Text;
using System.Text.Json;
using AuditService.Application.Events;
using AuditService.Application.Interfaces.Cache;
using AuditService.Application.Interfaces.Repositories;
using AuditService.Infrastructure.Messaging;
using AuditService.Infrastructure.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace AuditService.Tests.Infrastructure.Messaging;

public class ProfileEventsConsumerCacheTests
{
    private const int UserId = 2;

    private readonly Mock<IUserProfileHistoryRepository> _repository = new();
    private readonly Mock<IUserProfileCache> _cache = new();
    private readonly Mock<IChannel> _channel = new();
    private readonly ProfileEventsConsumer _consumer;

    public ProfileEventsConsumerCacheTests()
    {
        _consumer = new ProfileEventsConsumer(_repository.Object,
            NullLogger<ProfileEventsConsumer>.Instance, Options.Create(new RabbitMqSettings
            {
                HostName = "localhost",
                UserName = "guest",
                Password = "guest",
                QueueName = "audit.user-profile"
            }), _cache.Object);
    }

    private static BasicDeliverEventArgs Delivery(object payload) => new(
        consumerTag: "test",
        deliveryTag: 1,
        redelivered: false,
        exchange: "",
        routingKey: "",
        properties: new BasicProperties { MessageId = "m1" },
        body: JsonSerializer.SerializeToUtf8Bytes(payload),
        cancellationToken: default);

    private static UserProfileUpdated ValidEvent() => new()
    {
        EventId = Guid.NewGuid(),
        SchemaVersion = 1,
        UserId = 2,
        Version = 1,
        OccurredAt = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero),
        Snapshot = new ProfileSnapshot { Name = "Danylo", Email = "danylo@gmail.com" }
    };


    private void RepositoryReturns(bool added) =>
        _repository.Setup(r => r.TryAddUserProfileAsync(It.IsAny<UserProfileUpdated>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(added);

    private void VerifyAcked(Times times) =>
        _channel.Verify(c => c.BasicAckAsync(1, false, It.IsAny<CancellationToken>()), times);

    [Fact]
    public async Task Handle_NewEvent_RemovesCacheKeyAndAcks()
    {
        var ct = TestContext.Current.CancellationToken;
        RepositoryReturns(true);

        await _consumer.HandleAsync(_channel.Object, Delivery(ValidEvent()), ct);

        _cache.Verify(c => c.RemoveAsync(UserId, It.IsAny<CancellationToken>()), Times.Once);
        VerifyAcked(Times.Once());
    }

    [Fact]
    public async Task Handle_DuplicateEvent_StillRemovesCacheKey()
    {
        var ct = TestContext.Current.CancellationToken;
        RepositoryReturns(false);

        await _consumer.HandleAsync(_channel.Object, Delivery(ValidEvent()), ct);

        _cache.Verify(c => c.RemoveAsync(UserId, It.IsAny<CancellationToken>()), Times.Once);
        VerifyAcked(Times.Once());
    }

    [Fact]
    public async Task Handle_CacheRemoveThrows_StillAcksAndDoesNotRequeue()
    {
        var ct = TestContext.Current.CancellationToken;
        RepositoryReturns(true);
        _cache.Setup(c => c.RemoveAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("redis down"));

        await _consumer.HandleAsync(_channel.Object, Delivery(ValidEvent()), ct);

        VerifyAcked(Times.Once());
        _channel.Verify(c => c.BasicNackAsync(It.IsAny<ulong>(), It.IsAny<bool>(), It.IsAny<bool>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_MalformedJson_DoesNotTouchCache()
    {
        var ct = TestContext.Current.CancellationToken;
        var args = new BasicDeliverEventArgs("t", 1, false, "", "",
            new BasicProperties { MessageId = "m1" }, "{ not json"u8.ToArray(), default);

        await _consumer.HandleAsync(_channel.Object, args, ct);

        _cache.Verify(c => c.RemoveAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_MongoWriteFails_DoesNotRemoveCacheKey()
    {
        var ct = TestContext.Current.CancellationToken;
        _repository.Setup(r => r.TryAddUserProfileAsync(It.IsAny<UserProfileUpdated>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("mongo down"));

        await _consumer.HandleAsync(_channel.Object, Delivery(ValidEvent()), ct);

        _cache.Verify(c => c.RemoveAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}