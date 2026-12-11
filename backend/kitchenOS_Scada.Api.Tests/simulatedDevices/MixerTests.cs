using Microsoft.VisualStudio.TestTools.UnitTesting;
using kitchenOS_Scada.Contract.Enums;
using kitchenOS.Simulator.Devices;

namespace kitchenOS_Scada.Api.Tests;

/// <summary>
/// Verifies JSON loading and lifecycle commands for the simulated mixer.
/// </summary>
[TestClass]
public class MixerTests
{
    [TestMethod]
    public void FromJson_PicksMotorAndSpeedFromTheLists()
    {
        // Mixer telemetry represents scalar values as single-item arrays.
        var mixer = Mixer.FromJson(JsonSamples.Parse("""
            { "motor": ["on"], "speed": [120], "power": [750], "energy": [15.2] }
            """));

        Assert.AreEqual(DeviceTypes.Mixer, mixer.DeviceType);
        Assert.AreEqual("on", mixer.Motor);
        Assert.AreEqual(120, mixer.Speed);
        Assert.AreEqual(750, mixer.Power);
        Assert.AreEqual(15.2, mixer.Energy);
    }

    [TestMethod]
    public void StartAndStop_ChangeTheMotor()
    {
        var mixer = new Mixer();

        // Starting and stopping should update the mixer motor state.
        mixer.StartComponent(null);
        Assert.AreEqual("on", mixer.Motor);

        mixer.StopComponent(null);
        Assert.AreEqual("off", mixer.Motor);
    }

    [TestMethod]
    public void Stop_KeepsOperatingReadingsAtZeroAcrossRefresh()
    {
        var mixer = Mixer.FromJson(JsonSamples.Parse("""
            { "motor": ["on"], "speed": [120], "power": [750], "energy": [15.2] }
            """));

        Assert.IsTrue(mixer.StopComponent(null));
        mixer.refreshFromJson();
        var readings = mixer.ReadPoints().ToDictionary(point => point.Name, point => point.Value);

        Assert.AreEqual("off", readings["motor"]);
        Assert.AreEqual(0d, readings["speed"]);
        Assert.AreEqual(0d, readings["power"]);
        Assert.AreEqual(0d, readings["energy"]);

        Assert.IsTrue(mixer.StartComponent(null));
        Assert.AreEqual(120d, mixer.ReadPoints().Single(point => point.Name == "speed").Value);
    }

    [TestMethod]
    public void TrySetMode_UpdatesTheMode()
    {
        var mixer = new Mixer();

        var accepted = mixer.TrySetMode("high", null, out var reason);

        Assert.IsTrue(accepted);
        Assert.IsNull(reason);
        Assert.AreEqual("high", mixer.Mode);
    }
}
