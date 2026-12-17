using System.Text.Json;
using kitchenOS_Scada.Contract.Enums;

namespace kitchenOS.Simulator.Devices;

// Simulates a mixer while preserving command-set speed values during updates.
public class Mixer : SimulatedDevice
{
    public string Motor { get; set; } = "off";
    public string Mode { get; set; } = "idle";
    public double Speed { get; set; }
    public double Power { get; set; }
    public double Energy { get; set; }

    public override int RefreshRate { get; } = 46000;


    private readonly List<double> speedChoices = new();
    private bool speedSetByCommand;

    private bool motorSetByCommand;

    public Mixer() : base( DeviceTypes.Mixer)
    {
    }

    public static Mixer FromJson(JsonElement json)
    {
        var mixer = new Mixer();
        Random random = new Random();
        mixer.Motor = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "motor"));
        mixer.Mode = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "mode"), mixer.Mode, false);
        mixer.Speed = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "speed"), mixer.Speed, false);
        mixer.Power = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "power"), mixer.Power, false);
        mixer.Energy = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "energy"), mixer.Energy, false);
        mixer.setJson(json);
        return mixer;
    }

    public override void refreshFromJson()
    {
        Random random = new Random();
        JsonElement json = _json;
        Motor = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "motor"), Motor, motorSetByCommand);
        if (!string.Equals(Motor, "off", StringComparison.OrdinalIgnoreCase))
        {
            Mode = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "mode"), Mode, false);
        }

        Speed = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "speed"), Speed, speedSetByCommand);
        Power = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "power"), Power, false);
        Energy = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "energy"), Energy, false);
    }

    public override void UpdateProperties(Random random)
    {
        // A commanded speed remains fixed until the device is recreated.
        Speed = DeviceJson.Pick(random, speedChoices, Speed, speedSetByCommand);
    }

    public override List<PointReading> ReadPoints()
    {
        bool isOff = string.Equals(Motor, "off", StringComparison.OrdinalIgnoreCase);
        return new List<PointReading>
        {
            new PointReading("motor", Motor, null, null),
            new PointReading("mode", Mode, null, null),
            new PointReading("speed", isOff ? 0 : Speed, "rpm", null),
            new PointReading("power", isOff ? 0 : Power, "W", null),
            new PointReading("energy", isOff ? 0 : Energy, "kWh", null)
        };
    }

    public override bool TrySetValue<T>(string name, T value, string? component, out string? reason)
    {
        if (name == "speed" && value is double speed)
        {
            Speed = speed;
            speedSetByCommand = true;
            reason = null;
            return true;
        }
        if (name == "motor" && value is string motor)
        {
            Motor = motor;
            motorSetByCommand = true;
            reason = null;
            return true;
        }

        reason = "unknown property";
        return false;
    }

    public override bool StartComponent(string? component)
    {
        Motor = "on";
        motorSetByCommand = true;
        return true;
    }

    public override bool StopComponent(string? component)
    {
        Motor = "off";
        motorSetByCommand = true;
        return true;
    }

    public override bool TrySetMode(string mode, string? component, out string? reason)
    {
        if (string.Equals(mode, "broil", StringComparison.OrdinalIgnoreCase))
        {
            reason = "The broil mode is not supported by a mixer.";
            return false;
        }

        Mode = mode;
        reason = null;
        return true;
    }

}
