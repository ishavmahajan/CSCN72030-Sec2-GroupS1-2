using System.Text.Json;
using kitchenOS_Scada.Contract.Enums;


namespace kitchenOS.Simulator.Devices;

// Simulates blender motor, speed, power, and energy telemetry.
public class Blender : SimulatedDevice
{
    public string Motor { get; set; } = "off";
    public string Mode { get; set; } = "LOW";
    public double Speed { get; set; }
    public double Power { get; set; }
    public double Energy { get; set; }
    public override int RefreshRate { get; } = 140000;


    private readonly List<double> speedChoices = new();
    private bool speedSetByCommand;

    private bool motorSetByCommand;

    public Blender() : base(DeviceTypes.Blender)
    {
        
    }

    public static Blender FromJson(JsonElement json)
    {
        var blender = new Blender();
        blender.Motor = DeviceJson.ReadText(json, "motor");
        blender.Mode = DeviceJson.ReadText(json, "mode");
        blender.Speed = DeviceJson.ReadNumber(json, "speed");
        blender.speedChoices.AddRange(DeviceJson.ReadNumberList(json, "speed"));
        blender.Power = DeviceJson.ReadNumber(json, "power");
        blender.Energy = DeviceJson.ReadNumber(json, "energy");
        return blender;
    }

    public override void refreshFromJson()
    {
        Random random = new Random();
        JsonElement json = _json;
        Motor = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "motor"), Motor, motorSetByCommand);
        // Mode = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "mode"));
        Speed = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "speed"), Speed, false);
        Power = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "power"), Power, false);
        Energy = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "energy"), Energy, false);
    }


    public override void UpdateProperties(Random random)
    {
        // Do not overwrite a speed explicitly set through a command.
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
        Mode = mode;
        reason = null;
        return true;
    }
}
