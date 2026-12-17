using Microsoft.VisualStudio.TestTools.UnitTesting;
using kitchenOS.Simulator;
using kitchenOS.Simulator.Devices;

namespace kitchenOS_Scada.Api.Tests.Simulator;

/// <summary>
/// Verifies that the device simulator loads and replaces device configurations correctly.
/// </summary>
[TestClass]
public class DeviceSimulatorLoadTests
{
    [TestMethod]
    public void Load_CreatesDevicesWithConfiguredNamesAndTypes()
    {
        var simulator = new DeviceSimulator();

        simulator.Load(
            """
            [
              { "deviceName": "Mixer-1", "deviceType": "MIXER" },
              { "deviceName": "Sink-1", "deviceType": "SINK" }
            ]
            """,
            DeviceSimulatorTestData.SimulationJson,
            new RecordingMessageBus());

        var devices = simulator.GetDevices();

        Assert.AreEqual(2, devices.Count);
        Assert.IsInstanceOfType(devices[0], typeof(Mixer));
        Assert.AreEqual("Mixer-1", devices[0].DeviceName);
        Assert.IsInstanceOfType(devices[1], typeof(Sink));
        Assert.AreEqual("Sink-1", devices[1].DeviceName);
        Assert.AreEqual(5000, devices[0].AlarmRefreshRate);
        Assert.AreEqual(5000, devices[1].AlarmRefreshRate);
    }

    [TestMethod]
    public void Load_ClearsDevicesFromPreviousConfiguration()
    {
        var simulator = new DeviceSimulator();
        var messageBus = new RecordingMessageBus();

        simulator.Load(
            """[{ "deviceName": "Mixer-1", "deviceType": "MIXER" }]""",
            DeviceSimulatorTestData.SimulationJson,
            messageBus);

        simulator.Load(
            """[{ "deviceName": "Blender-1", "deviceType": "BLENDER" }]""",
            DeviceSimulatorTestData.SimulationJson,
            messageBus);

        var devices = simulator.GetDevices();
        Assert.AreEqual(1, devices.Count);
        var device = devices.Single();
        Assert.IsInstanceOfType(device, typeof(Blender));
        Assert.AreEqual("Blender-1", device.DeviceName);
    }

    [TestMethod]
    public void GetAlarms_ReturnsDefinitionsForTheRequestedDeviceType()
    {
        var simulator = new DeviceSimulator();

        simulator.Load(
            """
            [
              { "deviceId": "MIX-001", "deviceName": "Mixer-1", "deviceType": "MIXER" },
              { "deviceId": "SNK-001", "deviceName": "Sink-1", "deviceType": "SINK" }
            ]
            """,
            DeviceSimulatorTestData.SimulationJson,
            new RecordingMessageBus());
        simulator.LoadAlarms(DeviceSimulatorTestData.AlarmJson);

        IReadOnlyList<DeviceAlarm> mixerAlarms = simulator.GetAlarms("MIX-001");
        IReadOnlyList<DeviceAlarm> sinkAlarms = simulator.GetAlarms("SNK-001");

        Assert.AreEqual("fault", mixerAlarms.Single().Code);
        Assert.AreEqual("Mixer motor overload protection tripped", mixerAlarms.Single().Text);
        Assert.AreEqual("leak", sinkAlarms.Single().Code);
        Assert.ThrowsExactly<KeyNotFoundException>(() => simulator.GetAlarms("MISSING"));
    }

    [TestMethod]
    public void Load_WithAlarms_PassesDefinitionsToEachLoadedDevice()
    {
        var simulator = new DeviceSimulator();

        simulator.Load(
            """
            [
              { "deviceId": "MIX-001", "deviceName": "Mixer-1", "deviceType": "MIXER" },
              { "deviceId": "SNK-001", "deviceName": "Sink-1", "deviceType": "SINK" }
            ]
            """,
            DeviceSimulatorTestData.SimulationJson,
            new RecordingMessageBus());
        simulator.LoadAlarms(DeviceSimulatorTestData.AlarmJson);

        Assert.AreEqual("fault", simulator.GetAlarms("MIX-001").Single().Code);
        Assert.AreEqual("leak", simulator.GetAlarms("SNK-001").Single().Code);

        foreach (var device in simulator.GetDevices())
        {
            Assert.IsNotNull(device.AlarmDefinitions);
            Assert.IsTrue(device.AlarmDefinitions.Count == 1);
        }
    }

    [TestMethod]
    public void LoadAlarms_BeforeDevices_AppliesMatchingDefinitionsToNewDevices()
    {
        var simulator = new DeviceSimulator();

        simulator.LoadAlarms(DeviceSimulatorTestData.AlarmJson);
        simulator.Load(
            """
            [
              { "deviceId": "MIX-001", "deviceType": "MIXER" },
              { "deviceId": "BLD-001", "deviceType": "BLENDER" }
            ]
            """,
            DeviceSimulatorTestData.SimulationJson,
            new RecordingMessageBus());

        Assert.AreEqual("fault", simulator.GetAlarms("MIX-001").Single().Code);
        Assert.AreEqual(0, simulator.GetAlarms("BLD-001").Count);
    }

    [TestMethod]
    public void LoadAlarms_Reload_ReplacesDefinitionsOnExistingDevices()
    {
        var simulator = new DeviceSimulator();

        simulator.Load(
            """[{ "deviceId": "MIX-001", "deviceType": "MIXER" }]""",
            DeviceSimulatorTestData.SimulationJson,
            new RecordingMessageBus());
        simulator.LoadAlarms(DeviceSimulatorTestData.AlarmJson);
        Assert.AreEqual("fault", simulator.GetAlarms("MIX-001").Single().Code);

        simulator.LoadAlarms(
            """
            {
              "MIXER": [
                { "code": "vibration-high", "severity": "warning", "text": "Mixer vibration exceeded the limit" }
              ]
            }
            """);

        DeviceAlarm alarm = simulator.GetAlarms("MIX-001").Single();
        Assert.AreEqual("vibration-high", alarm.Code);
        Assert.AreEqual("warning", alarm.Severity);
        Assert.AreEqual("Mixer vibration exceeded the limit", alarm.Text);
    }
}
