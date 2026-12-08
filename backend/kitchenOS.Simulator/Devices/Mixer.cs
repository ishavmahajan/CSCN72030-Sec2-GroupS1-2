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
    public override int AlarmRefreshRate { get; } = 18000;
    public override IReadOnlyList<DeviceAlarm> AlarmDefinitions { get; } =
    [
        new("fault", "critical", "Mixer motor overload protection tripped"),
        new("bowl-unlatched", "warning", "Mixer bowl latch opened during operation"),
        new("guard-open", "warning", "Mixer guard opened during operation"),
        new("agitator-jammed", "critical", "Mixer drive detected high motor current with the agitator stopped"),
        new("speed-feedback-lost", "warning", "Mixer speed sensor stopped reporting"),
        new("speed-mismatch", "warning", "Mixer speed differs from the commanded speed"),
        new("vibration-high", "warning", "Mixer vibration exceeds its operating limit"),
        new("motor-thermal-trip", "critical", "Mixer motor winding thermal switch tripped"),
        new("guard-interlock-fault", "critical", "Mixer guard interlock channels disagree and the drive is inhibited"),
        new("stop-feedback-fault", "critical", "Mixer drive still reports shaft motion after the stop timeout")
    ];


    private readonly List<double> speedChoices = new();
    private bool speedSetByCommand;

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
        Motor = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "motor"));
        Mode = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "mode"), Mode, false);
        Speed = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "speed"), Speed, false);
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
        return new List<PointReading>
        {
            new PointReading("motor", Motor, null, null),
            new PointReading("mode", Mode, null, null),
            new PointReading("speed", Speed, "rpm", null),
            new PointReading("power", Power, "W", null),
            new PointReading("energy", Energy, "kWh", null)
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
            reason = null;
            return true;
        }

        reason = "unknown property";
        return false;
    }

    public override bool StartComponent(string? component)
    {
        Motor = "on";
        return true;
    }

    public override bool StopComponent(string? component)
    {
        Motor = "off";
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
