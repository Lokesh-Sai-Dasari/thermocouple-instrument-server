namespace Thermo;

/// <summary>Converts between temperature and voltage for one thermocouple type.</summary>
public class Thermocouple
{
    readonly NistFile nist;
    readonly double[] gridT, gridE;

    public Thermocouple(char type)
    {
        nist = NistFile.Load(type);
        Low = nist.Forward[0].Low;
        High = nist.Forward[^1].High;
        // Coarse grid used only to pick a starting bracket for the inverse.
        // Type B dips below zero volts near 21 C, so its inverse starts where the curve is one-to-one.
        InverseLow = nist.Type == 'B' ? 50 : Low;
        var n = (int)Math.Ceiling((High - InverseLow) / 5) + 1;
        gridT = [.. Enumerable.Range(0, n).Select(i => Math.Min(High, InverseLow + 5.0 * i))];
        gridE = [.. gridT.Select(Millivolts)];
    }

    public char Type => nist.Type;
    public double Low { get; }
    public double High { get; }
    public double InverseLow { get; }
    public IReadOnlyList<TableEntry> PrintedTable => nist.Table;

    /// <summary>Voltage of a thermocouple whose other end is held at 0 C.</summary>
    public double Millivolts(double celsius)
    {
        if (double.IsNaN(celsius) || celsius < Low || celsius > High)
            throw new ArgumentOutOfRangeException(nameof(celsius), $"Type {Type} covers {Low} to {High} C");
        var piece = nist.Forward.First(p => celsius <= p.High);
        double e = 0;
        for (var i = piece.Coefficients.Length - 1; i >= 0; i--) e = e * celsius + piece.Coefficients[i];
        if (nist.Extra is { } x && celsius > 0) e += x.A0 * Math.Exp(x.A1 * (celsius - x.A2) * (celsius - x.A2));
        return e;
    }

    /// <summary>Temperature for a voltage, by bisection on the exact forward curve instead of NIST's approximate inverse.</summary>
    public double Celsius(double millivolts)
    {
        if (double.IsNaN(millivolts) || millivolts < gridE[0] || millivolts > gridE[^1])
            throw new ArgumentOutOfRangeException(nameof(millivolts), $"Type {Type} covers {gridE[0]:F3} to {gridE[^1]:F3} mV");
        var k = Array.BinarySearch(gridE, millivolts);
        if (k >= 0) return gridT[k];
        double lo = gridT[~k - 1], hi = gridT[~k];
        for (var i = 0; i < 40; i++)
        {
            var mid = (lo + hi) / 2;
            if (Millivolts(mid) < millivolts) lo = mid; else hi = mid;
        }
        return (lo + hi) / 2;
    }

    /// <summary>Tip temperature from the measured voltage and the temperature of the terminals. The correction is added as a voltage.</summary>
    public double Compensated(double measuredMillivolts, double terminalCelsius) => Celsius(measuredMillivolts + Millivolts(terminalCelsius));

    /// <summary>The common shortcut: convert first, then add the terminal temperature in degrees. Kept to measure how wrong it is.</summary>
    public double Shortcut(double measuredMillivolts, double terminalCelsius) => Celsius(measuredMillivolts) + terminalCelsius;
}
