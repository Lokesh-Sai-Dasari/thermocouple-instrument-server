using System.Globalization;
using Thermo;

namespace Instrument;

/// <summary>A simulated multi-channel thermocouple scanner: a noisy, rounded voltage reading per channel plus a terminal temperature.</summary>
public class Scanner(int channels = 8, int seed = 1)
{
    public const double MicrovoltsPerCount = 0.5, NoiseMicrovolts = 1.0, FullScaleMillivolts = 80;
    readonly Random random = new(seed);
    readonly Lock gate = new();
    readonly Channel[] all = [.. Enumerable.Range(0, channels).Select(_ => new Channel())];
    static readonly Dictionary<char, Thermocouple> Types = "BEJKNRST".ToDictionary(c => c, c => new Thermocouple(c));

    class Channel { public Thermocouple Sensor = Types['K']; public double TipCelsius = 25; public bool Broken; }

    public int Count => all.Length;
    public double TerminalCelsius { get; set; } = 23.4;

    public void SetType(int channel, char type)
    {
        if (!Types.TryGetValue(char.ToUpperInvariant(type), out var t)) throw new InstrumentException(-224, "Illegal parameter value");
        lock (gate) At(channel).Sensor = t;
    }
    public char TypeOf(int channel) => At(channel).Sensor.Type;
    /// <summary>Test hook: what the simulated sensor tip is really at, and whether its wire has snapped.</summary>
    public void Simulate(int channel, double tipCelsius, bool broken = false) { lock (gate) { At(channel).TipCelsius = tipCelsius; At(channel).Broken = broken; } }

    public double ReadMillivolts(int channel)
    {
        lock (gate)
        {
            var c = At(channel);
            if (c.Broken) return double.PositiveInfinity;
            var noise = NoiseMicrovolts * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
            var microvolts = (c.Sensor.Millivolts(c.TipCelsius) - c.Sensor.Millivolts(TerminalCelsius)) * 1000 + noise;
            return Math.Round(microvolts / MicrovoltsPerCount) * MicrovoltsPerCount / 1000;
        }
    }

    /// <summary>9.9E37 is what SCPI instruments return for "no valid reading": a broken wire must never look like a temperature.</summary>
    public double ReadCelsius(int channel)
    {
        var mv = ReadMillivolts(channel);
        if (Math.Abs(mv) > FullScaleMillivolts) return 9.9e37;
        try { return At(channel).Sensor.Compensated(mv, TerminalCelsius); }
        catch (ArgumentOutOfRangeException) { return 9.9e37; }
    }

    Channel At(int channel) => channel >= 1 && channel <= all.Length ? all[channel - 1] : throw new InstrumentException(-222, "Data out of range");
}

public class InstrumentException(int code, string message) : Exception(message) { public int Code { get; } = code; }

/// <summary>Understands a small set of SCPI commands, the text language most bench instruments speak. One session per connection.</summary>
public class ScpiSession(Scanner scanner)
{
    readonly Queue<string> errors = new();

    /// <summary>Returns the reply, or null for a command that has none. Mistakes go to the error queue, as on a real instrument.</summary>
    public string? Handle(string line)
    {
        try { return Run(line.Trim()); }
        catch (InstrumentException e) { if (errors.Count < 20) errors.Enqueue($"{e.Code},\"{e.Message}\""); return null; }
    }

    string? Run(string line)
    {
        if (line == "") return null;
        var cut = line.IndexOf(' ');
        var (head, rest) = cut < 0 ? (line.ToUpperInvariant(), "") : (line[..cut].ToUpperInvariant(), line[(cut + 1)..].Trim());
        switch (head)
        {
            case "*IDN?": return "OpenBench,TC-SIM,0,1.0";
            case "*CLS": errors.Clear(); return null;
            case "SYST:ERR?" or "SYSTEM:ERROR?": return errors.TryDequeue(out var e) ? e : "0,\"No error\"";
            case "SENS:TEMP:TYPE" or "SENSE:TEMPERATURE:TYPE":
                var p = rest.Split(',', 2);
                if (p.Length != 2 || p[0].Trim().Length != 1) throw new InstrumentException(-109, "Missing parameter");
                var wanted = Channels(p[1]);
                foreach (var c in wanted) scanner.SetType(c, p[0].Trim()[0]);
                return null;
            case "SENS:TEMP:TYPE?" or "SENSE:TEMPERATURE:TYPE?": return string.Join(",", Channels(rest).Select(c => scanner.TypeOf(c)));
            case "MEAS:TEMP?" or "MEASURE:TEMPERATURE?": return string.Join(",", Channels(rest).Select(c => Number(scanner.ReadCelsius(c))));
            case "MEAS:VOLT?" or "MEASURE:VOLTAGE?": return string.Join(",", Channels(rest).Select(c => { var v = scanner.ReadMillivolts(c); return Number(double.IsInfinity(v) ? 9.9e37 : v / 1000); }));
            default: throw new InstrumentException(-113, "Undefined header");
        }
    }

    static string Number(double v) => v.ToString("+0.000000E+00;-0.000000E+00", CultureInfo.InvariantCulture);

    /// <summary>"(@1,3:5)" means channels 1, 3, 4 and 5.</summary>
    List<int> Channels(string text)
    {
        text = text.Trim();
        if (!text.StartsWith("(@") || !text.EndsWith(')')) throw new InstrumentException(-109, "Missing parameter");
        var list = new List<int>();
        foreach (var part in text[2..^1].Split(','))
        {
            var ends = part.Split(':');
            if (ends.Length > 2 || !ends.All(x => int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out _))) throw new InstrumentException(-102, "Syntax error");
            int a = int.Parse(ends[0], CultureInfo.InvariantCulture), b = int.Parse(ends[^1], CultureInfo.InvariantCulture);
            if (a < 1 || b > scanner.Count || a > b) throw new InstrumentException(-222, "Data out of range");
            for (var c = a; c <= b; c++) list.Add(c);
        }
        return list;
    }
}
