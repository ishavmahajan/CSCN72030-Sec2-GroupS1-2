using System.Text.Json;
using kitchenOS_Scada.Api.Features.Devices;
using kitchenOS_Scada.Api.Features.Devices.Contracts;
using kitchenOS_Scada.Api.Features.Devices.Queries;
using kitchenOS_Scada.Api.Features.Devices.Registration;
using kitchenOS_Scada.Api.Features.Devices.Removal;
using kitchenOS_Scada.Api.Persistence.Entities;
using kitchenOS_Scada.Api.Persistence.Repositories;
using kitchenOS_Scada.Api.Tests.Simulator;
using kitchenOS_Scada.Contract.Enums;
using kitchenOS_Scada.Contract.Events;
using kitchenOS_Scada.Contract.Infrastructure.Bus;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace kitchenOS_Scada.Api.Tests.Inventory;

[TestClass]
public sealed class DeviceInventoryServiceTests
{
    private readonly InventoryRepository repository = new();
    private readonly RecordingMessageBus bus = new();

    [TestMethod]
    public async Task Register_StoresTrimmedDeviceAndPublishesInventoryEvent()
    {
        var result = await new DeviceRegistrationService(repository, bus)
            .RegisterAsync(new RegisterDeviceRequest("  Prep Mixer  ", 4, "  Test description  "));

        Assert.AreEqual(DeviceOperationError.None, result.Error);
        Assert.IsNotNull(result.Value);
        Assert.AreEqual("MIX-101", result.Value.DeviceId);
        Assert.AreEqual("Prep Mixer", result.Value.DeviceName);
        Assert.AreEqual("Test description", result.Value.Description);
        Assert.IsTrue(result.Value.IsActive);
        Assert.AreEqual(1, repository.Saves);
        var published = bus.Messages.Single();
        Assert.AreEqual(MessageChannels.DeviceInventoryUpdates, published.Channel);
        var registered = (DeviceRegistered)published.Message;
        Assert.AreEqual(result.Value.DeviceId, registered.Device.DeviceId);
        Assert.AreEqual(result.Value.DeviceName, registered.Device.DeviceName);
        Assert.AreEqual(DeviceTypes.Mixer, registered.Device.DeviceType);
        Assert.AreNotEqual(Guid.Empty, registered.EventId);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    public async Task Register_RejectsBlankName(string name)
    {
        var result = await new DeviceRegistrationService(repository, bus)
            .RegisterAsync(new RegisterDeviceRequest(name, 4, null));
        Assert.AreEqual(DeviceOperationError.ValidationFailed, result.Error);
        Assert.AreEqual(0, repository.Saves);
        Assert.IsNull(repository.Device);
        Assert.AreEqual(0, bus.Messages.Count);
    }

    [TestMethod]
    [DataRow(201, 0)]
    [DataRow(1, 1001)]
    public async Task Register_RejectsOversizedInput(int nameLength, int descriptionLength)
    {
        var result = await new DeviceRegistrationService(repository, bus)
            .RegisterAsync(new RegisterDeviceRequest(new string('x', nameLength), 4,
                new string('y', descriptionLength)));
        Assert.AreEqual(DeviceOperationError.ValidationFailed, result.Error);
        Assert.IsNull(repository.Device);
        Assert.AreEqual(0, repository.Saves);
        Assert.AreEqual(0, bus.Messages.Count);
    }

    [TestMethod]
    public async Task Register_RejectsUnknownDeviceType()
    {
        var result = await new DeviceRegistrationService(repository, bus)
            .RegisterAsync(new RegisterDeviceRequest("Mixer", 999, null));
        Assert.AreEqual(DeviceOperationError.InvalidDeviceType, result.Error);
        Assert.AreEqual(0, repository.Saves);
        Assert.AreEqual(0, bus.Messages.Count);
    }

    [TestMethod]
    public async Task Register_ReportsBusFailureAfterSaving()
    {
        bus.PublishFailure = new TimeoutException();
        var result = await new DeviceRegistrationService(repository, bus)
            .RegisterAsync(new RegisterDeviceRequest("Mixer", 4, null));
        Assert.AreEqual(DeviceOperationError.EventPublicationFailed, result.Error);
        Assert.AreEqual(1, repository.Saves);
        Assert.IsTrue(repository.Device!.IsActive);
        Assert.AreEqual(0, bus.Messages.Count);
    }

    [TestMethod]
    public async Task Remove_DeactivatesDeviceAndPublishesRemovalEvent()
    {
        await SeedDevice();
        var result = await new DeviceRemovalService(repository, bus).RemoveAsync("MIX-101");
        Assert.AreEqual(DeviceOperationError.None, result.Error);
        Assert.IsTrue(result.Value);
        Assert.IsFalse(repository.Device!.IsActive);
        Assert.AreEqual(2, repository.Saves);
        var published = bus.Messages.Single();
        Assert.AreEqual(MessageChannels.DeviceInventoryRemovals, published.Channel);
        var removed = (DeviceRemoved)published.Message;
        Assert.AreEqual("MIX-101", removed.DeviceId);
        Assert.AreEqual(repository.Device.UpdatedAtUtc, removed.OccurredAtUtc);
    }

    [TestMethod]
    public async Task Remove_UnknownDeviceDoesNotPublish()
    {
        var result = await new DeviceRemovalService(repository, bus).RemoveAsync("missing");
        Assert.AreEqual(DeviceOperationError.NotFound, result.Error);
        Assert.IsFalse(result.Value);
        Assert.AreEqual(0, repository.Saves);
        Assert.AreEqual(0, bus.Messages.Count);
    }

    [TestMethod]
    public async Task Remove_ReportsBusFailureAfterDeactivation()
    {
        await SeedDevice();
        bus.PublishFailure = new TimeoutException();
        var result = await new DeviceRemovalService(repository, bus).RemoveAsync("MIX-101");
        Assert.AreEqual(DeviceOperationError.EventPublicationFailed, result.Error);
        Assert.IsFalse(repository.Device!.IsActive);
        Assert.AreEqual(2, repository.Saves);
        Assert.AreEqual(0, bus.Messages.Count);
    }

    [TestMethod]
    public async Task Query_ReturnsMostRecentTelemetryAndInventoryMetadata()
    {
        await SeedDevice();
        var now = DateTimeOffset.UtcNow;
        repository.Device!.Events.Add(Telemetry(now.AddMinutes(-1), 100));
        repository.Device.Events.Add(Telemetry(now, 180));
        var service = new DeviceQueryService(repository);
        var device = await service.GetByIdAsync("MIX-101");
        Assert.IsNotNull(device);
        Assert.AreEqual(now, device.LastTelemetryAtUtc!.Value);
        var point = device.ReadPoints!.Single();
        Assert.AreEqual("speed", point.Name);
        Assert.AreEqual(180, ((JsonElement)point.Value).GetInt32());
        Assert.AreEqual("rpm", point.Unit);
        Assert.AreEqual("MIXER", device.DeviceType);
        Assert.AreEqual("MIX-101", (await service.GetActiveAsync()).Single().DeviceId);
    }

    [TestMethod]
    public async Task Query_MalformedTelemetryReturnsDeviceWithEmptyPoints()
    {
        await SeedDevice();
        repository.Device!.Events.Add(new EventEntity
        {
            OccurredAtUtc = DateTimeOffset.UtcNow,
            PayloadJson = "{invalid"
        });
        var device = await new DeviceQueryService(repository).GetByIdAsync("MIX-101");
        Assert.IsNotNull(device);
        Assert.AreEqual(0, device.ReadPoints!.Count);
    }

    [TestMethod]
    public async Task Query_DeviceWithoutTelemetryReturnsEmptyPoints()
    {
        await SeedDevice();
        var device = await new DeviceQueryService(repository).GetByIdAsync("MIX-101");
        Assert.IsNotNull(device);
        Assert.AreEqual(0, device.ReadPoints!.Count);
        Assert.IsNull(device.LastTelemetryAtUtc);
    }

    [TestMethod]
    public async Task Query_UnknownOrRemovedDevicesAreNotReturned()
    {
        await SeedDevice();
        var service = new DeviceQueryService(repository);
        Assert.IsNull(await service.GetByIdAsync("missing"));
        await new DeviceRemovalService(repository, bus).RemoveAsync("MIX-101");
        Assert.IsNull(await service.GetByIdAsync("MIX-101"));
        Assert.AreEqual(0, (await service.GetActiveAsync()).Count);
    }

    private async Task SeedDevice()
    {
        await new DeviceRegistrationService(repository, new RecordingMessageBus())
            .RegisterAsync(new RegisterDeviceRequest("Mixer", 4, null));
    }

    private static EventEntity Telemetry(DateTimeOffset time, int speed) => new()
    {
        OccurredAtUtc = time,
        PayloadJson = JsonSerializer.Serialize(new TelemetryBody
        {
            Values = [new TelemetryPoint { Name = "speed", Value = speed, Unit = "rpm" }]
        })
    };

    // Test double keeps these service tests independent of the database and Redis.
    private sealed class InventoryRepository : IDeviceRepository
    {
        public DeviceEntity? Device { get; private set; }
        public int Saves { get; private set; }

        public Task<IReadOnlyList<DeviceEntity>> GetActiveAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DeviceEntity>>(Device is { IsActive: true } device ? [device] : []);

        public Task<DeviceEntity?> GetByIdAsync(string deviceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Device is { IsActive: true } device && device.DeviceId == deviceId ? device : null);

        public async Task<bool> ExistsAsync(string deviceId, CancellationToken cancellationToken = default) =>
            await GetByIdAsync(deviceId, cancellationToken) is not null;

        public Task AddAsync(DeviceEntity device, CancellationToken cancellationToken = default)
        {
            if (device.DeviceTypeId != 4)
                throw new ArgumentOutOfRangeException(nameof(device.DeviceTypeId));
            device.DeviceId = "MIX-101";
            device.DeviceType = new DeviceTypeEntity { DeviceTypeId = 4, Name = "MIXER" };
            Device = device;
            return Task.CompletedTask;
        }

        public async Task<bool> DeactivateAsync(string deviceId, DateTimeOffset deactivatedAtUtc,
            CancellationToken cancellationToken = default)
        {
            var device = await GetByIdAsync(deviceId, cancellationToken);
            if (device is null) return false;
            device.IsActive = false;
            device.UpdatedAtUtc = deactivatedAtUtc;
            return true;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            Saves++;
            return Task.CompletedTask;
        }
    }
}
