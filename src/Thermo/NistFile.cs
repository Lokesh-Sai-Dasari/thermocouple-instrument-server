using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Thermo;

public record Piece(double Low, double High, double[] Coefficients);
public record Exponential(double A0, double A1, double A2);
public record TableEntry(int Celsius, double Millivolts);

/// <summary>Reads one of NIST's published thermocouple files: the printed table, the forward polynomials and the approximate inverse.</summary>
public partial class NistFile
{
    public required char Type { get; init; }
    public required IReadOnlyList<TableEntry> Table { get; init; }
    public required IReadOnlyList<Piece> Forward { get; init; }
    public Exponential? Extra { get; init; }

    static double D(string s) => double.Parse(s.Replace(" ", ""), NumberStyles.Float, CultureInfo.InvariantCulture);

    public static NistFile Load(char type)
    {
        type = char.ToUpperInvariant(type);
        var name = $"Thermo.nist.type_{char.ToLowerInvariant(type)}.tab";
        using var stream = typeof(NistFile).Assembly.GetManifestResourceStream(name)
            ?? throw new ArgumentException($"No NIST table for thermocouple type '{type}'");
        using var reader = new StreamReader(stream, Encoding.Latin1);
        return Parse(type, reader.ReadToEnd());
    }

    public static NistFile Parse(char type, string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var table = new SortedDictionary<int, double>();
        var forward = new List<Piece>();
        Exponential? extra = null;
        var inForward = false;
        var previousStart = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var range = RangeLine().Match(line);
            if (range.Success && !line.TrimStart().StartsWith('*'))
            {
                inForward = true;
                var degree = int.Parse(range.Groups[3].Value, CultureInfo.InvariantCulture);
                var c = Enumerable.Range(1, degree + 1).Select(k => D(lines[i + k])).ToArray();
                forward.Add(new Piece(D(range.Groups[1].Value), D(range.Groups[2].Value), c));
                i += degree + 1;
            }
            else if (line.StartsWith("exponential"))
            {
                double Next(int k) => D(lines[i + k].Split('=')[1]);
                extra = new Exponential(Next(1), Next(2), Next(3));
            }
            else if (!inForward && RowLine().IsMatch(line))
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var start = int.Parse(parts[0], CultureInfo.InvariantCulture);
                // Rows count away from zero. There can be two rows labelled 0: the one that follows the negative rows counts down.
                var step = start < 0 || (start == 0 && previousStart < 0) ? -1 : 1;
                previousStart = start;
                for (var k = 1; k < parts.Length; k++) table[start + step * (k - 1)] = D(parts[k]);
            }
        }
        if (table.Count == 0 || forward.Count == 0) throw new FormatException($"The file for type {type} has no table or no coefficients");
        return new NistFile { Type = type, Table = [.. table.Select(p => new TableEntry(p.Key, p.Value))], Forward = forward, Extra = extra };
    }

    [GeneratedRegex(@"^\s*range:\s*([-\d.]+)\s*,\s*([-\d.]+)\s*,\s*(\d+)")] private static partial Regex RangeLine();
    [GeneratedRegex(@"^\s*-?\d+(\s+-?\d+\.\d+){1,11}\s*$")] private static partial Regex RowLine();
}
