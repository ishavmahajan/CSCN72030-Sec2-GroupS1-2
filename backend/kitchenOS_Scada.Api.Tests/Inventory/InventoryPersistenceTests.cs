using System.Text.Json;
using kitchenOS_Scada.Api.Infrastructure.Bus;
using kitchenOS_Scada.Api.Notifier;
using kitchenOS_Scada.Api.Persistence;
using kitchenOS_Scada.Api.Persistence.Entities;
using kitchenOS_Scada.Api.Persistence.Repositories;
using kitchenOS_Scada.Contract.Enums;
using kitchenOS_Scada.Contract.Events;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace kitchenOS_Scada.Api.Tests.Inventory;

[TestClass]
public sealed class InventoryPersistenceTests
{
    private readonly SqliteConnection database = new("Data Source=:memory:");
    private DbContextOptions<KitchenOsDbContext> options = default!;

    [TestInitialize]
    public async Task Initialize()
    {
        await database.OpenAsync();
        options = new DbContextOptionsBuilder<KitchenOsDbContext>().UseSqlite(database).Options;
        await using var db = new KitchenOsDbContext(options);
        await db.Database.EnsureCreatedAsync();
    }

    [TestCleanup]
    public void Cleanup() => database.Dispose();

    [TestMethod]
    public async Task Repository_AllocatesNewIdEvenAfterEarlierDeviceWasRemoved()
    {
        await using var db = new KitchenOsDbContext(options);
        var repository = new DeviceRepository(db);
        var first = NewMixer();
        await repository.AddAsync(first);
        await repository.SaveChangesAsync();
        Assert.IsTrue(first.DeviceId.StartsWith("MIX-", StringComparison.Ordinal));
        Assert.IsTrue(await repository.ExistsAsync(first.DeviceId));
        Assert.IsTrue(await repository.DeactivateAsync(first.DeviceId, DateTimeOffset.UtcNow));
        await repository.SaveChangesAsync();
        Assert.IsFalse(await repository.ExistsAsync(first.DeviceId));

        var second = NewMixer();
        await repository.AddAsync(second);
        await repository.SaveChangesAsync();
        Assert.AreNotEqual(first.DeviceId, second.DeviceId);
        Assert.IsTrue(await repository.ExistsAsync(second.DeviceId));

        // Verify the rows from a fresh context, rather than the change tracker.
        await using var verification = new KitchenOsDbContext(options);
        Assert.IsFalse((await verification.Devices.FindAsync(first.DeviceId))!.IsActive);
        Assert.IsTrue((await verification.Devices.FindAsync(second.DeviceId))!.IsActive);
    }

    [TestMethod]
    public async Task Repository_InvalidTypeCannotBeSaved()
    {
        await using var db = new KitchenOsDbContext(options);
        var repository = new DeviceRepository(db);
        int before = await db.Devices.CountAsync();
        var device = NewMixer();
        device.DeviceTypeId = 999;
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => repository.AddAsync(device));
        await repository.SaveChangesAsync();
        Assert.AreEqual(before, await db.Devices.CountAsync());
    }

    [TestMethod]
    public async Task TelemetryHandler_PersistsDeviceReadingAndNotifiesClient()
    {
        var notifier = new RecordingNotifier();
        var handler = new TelemetryEventHandler(notifier, new ContextFactory(options));
        var occurred = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.FromHours(-5));
        var envelope = new EventEnvelope
        {
            EventName = "telemetry",
            DeviceId = "MIX-001",
            DeviceType = DeviceTypes.Mixer,
            Timestamp = occurred.ToString("O"),
            Message = new TelemetryBody
            {
                Values = [new TelemetryPoint { Name = "speed", Value = 180, Unit = "rpm" }]
            }
        };
        await handler.HandleAsync(envelope, CancellationToken.None);

        await using var verification = new KitchenOsDbContext(options);
        var saved = await verification.Events.SingleAsync();
        Assert.AreEqual("MIX-001", saved.DeviceId);
        Assert.AreEqual(1, saved.EventTypeId);
        Assert.AreEqual(occurred.ToUniversalTime(), saved.OccurredAtUtc);
        var reading = JsonSerializer.Deserialize<TelemetryBody>(saved.PayloadJson)!.Values.Single();
        Assert.AreEqual("speed", reading.Name);
        Assert.AreEqual(180, ((JsonElement)reading.Value).GetInt32());
        Assert.AreEqual("rpm", reading.Unit);
        Assert.AreSame(envelope, notifier.Event);
    }

    private static DeviceEntity NewMixer() => new()
    {
        DeviceId = "",
        DeviceName = "Integration Mixer",
        DeviceTypeId = 4,
        CreatedAtUtc = DateTimeOffset.UtcNow,
        UpdatedAtUtc = DateTimeOffset.UtcNow
    };

    private sealed class ContextFactory(DbContextOptions<KitchenOsDbContext> options)
        : IDbContextFactory<KitchenOsDbContext>
    {
        public KitchenOsDbContext CreateDbContext() => new(options);
    }

    private sealed class RecordingNotifier : IClientNotifier
    {
        public IEvent? Event { get; private set; }
        public Task Notify(IEvent deviceEvent, CancellationToken cancellationToken = default)
        {
            Event = deviceEvent;
            return Task.CompletedTask;
        }
    }
}
