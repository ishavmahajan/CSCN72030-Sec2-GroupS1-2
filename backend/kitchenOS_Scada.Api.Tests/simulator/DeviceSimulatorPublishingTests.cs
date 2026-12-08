using Microsoft.VisualStudio.TestTools.UnitTesting;
using kitchenOS.Simulator;
using kitchenOS_Scada.Contract.Events;
using kitchenOS_Scada.Contract.Infrastructure.Bus;

namespace kitchenOS_Scada.Api.Tests.Simulator;

/// <summary>
/// Verifies telemetry publication for every device loaded by the simulator.
/// </summary>
[TestClass]
public class DeviceSimulatorPublishingTests
{
    [TestMethod]
    public async Task PublishEvents_PublishesTelemetryForEachLoadedDevice()
    {
        var simulator = new DeviceSimulator();
        var messageBus = new RecordingMessageBus();

        simulator.Load(
            """
            [
              { "deviceName": "Mixer-1", "deviceType": "MIXER" },
              { "deviceName": "Sink-1", "deviceType": "SINK" }
            ]
            """,
            DeviceSimulatorTestData.SimulationJson,
            messageBus);
        simulator.LoadAlarms(DeviceSimulatorTestData.AlarmJson);

        await simulator.PublishEvents();

        var telemetryMessages = messageBus.Messages
            .Where(message => message.Channel == MessageChannels.TelemetryEvents)
            .ToArray();
        Assert.AreEqual(2, telemetryMessages.Length);
        Assert.IsTrue(messageBus.Messages.All(message =>
            message.Channel == MessageChannels.TelemetryEvents));
        foreach (var message in telemetryMessages)
        {
            var envelope = message.Message as EventEnvelope;
            Assert.IsNotNull(envelope);
            Assert.AreEqual("telemetry", envelope.EventName);
            Assert.AreNotEqual(Guid.Empty.ToString(), envelope.DeviceId);
            Assert.IsInstanceOfType(envelope.Message, typeof(TelemetryBody));
        }
    }

    [TestMethod]
    public async Task DeviceAlarmTasks_PublishEachDevicesOwnConfiguredAlarm()
    {
        var simulator = new DeviceSimulator();
        var messageBus = new RecordingMessageBus();

        simulator.Load(
            "[]",
            DeviceSimulatorTestData.SimulationJson,
            messageBus);
        simulator.LoadAlarms(DeviceSimulatorTestData.AlarmJson);

        var sink = new FastAlarmSink();
        sink.setDeviceId("SNK-001");

        await simulator.StartDeviceSimulation(sink, CancellationToken.None);
        try
        {
            await messageBus.WaitForAlarmAsync("SNK-001");
        }
        finally
        {
            await simulator.StopDeviceSimulationAsync("SNK-001");
        }

        var alarmMessage = messageBus.Messages.First(message =>
            message.Channel == MessageChannels.AlarmEvents);
        var envelope = alarmMessage.Message as EventEnvelope;
        Assert.IsNotNull(envelope);
        Assert.AreEqual("alarm", envelope.EventName);
        Assert.AreEqual("SNK-001", envelope.DeviceId);
        Assert.IsInstanceOfType(envelope.Message, typeof(AlarmBody));

        var body = (AlarmBody)envelope.Message;
        Assert.AreEqual("leak", body.Code);
        Assert.AreEqual("critical", body.Severity);
    }

    private sealed class FastAlarmSink : kitchenOS.Simulator.Devices.Sink
    {
        public override int AlarmRefreshRate => 1;
        public override IReadOnlyList<DeviceAlarm> AlarmDefinitions { get; } =
        [
            new("leak", "critical", "Leak sensor beneath the sink detected water")
        ];
    }
}
