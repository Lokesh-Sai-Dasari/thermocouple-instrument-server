using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using Instrument;
using Thermo;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Contains("--report")) { await Report(); return; }

var scanner = new Scanner();
double[] tips = [21, 100, 250.5, 400, 37, 660.3, -78.5, 25];
for (var i = 0; i < tips.Length; i++) scanner.Simulate(i + 1, tips[i], broken: i == 7);
await using var server = new Server(scanner);
server.Start();
Console.WriteLine($"Listening on 127.0.0.1:{server.Port}. Try: MEAS:TEMP? (@1:8)   Ctrl+C to stop.");
await Task.Delay(Timeout.Infinite);

static async Task Report()
{
    int entries = 0, same = 0; double worstV = 0, worstT = 0;
    Console.WriteLine("type  printed  match  worst mV   worst C back  shortcut worst C (terminals at 25 C)");
    foreach (var type in "BEJKNRST")
    {
        var t = new Thermocouple(type);
        int ok = 0; double dv = 0, dt = 0, shortcut = 0, at = 0;
        foreach (var e in t.PrintedTable)
        {
            var mv = t.Millivolts(e.Celsius);
            // Within half of the last printed digit (tiny allowance for exact halves).
            if (Math.Abs(mv - e.Millivolts) <= 0.0005 + 1e-9) ok++;
            dv = Math.Max(dv, Math.Abs(mv - e.Millivolts));
            if (e.Celsius < t.InverseLow) continue;
            dt = Math.Max(dt, Math.Abs(t.Celsius(mv) - e.Celsius));
            if (e.Celsius < 0 || type == 'B') continue;
            var measured = mv - t.Millivolts(25);
            if (measured < 0) continue;
            var miss = Math.Abs(t.Shortcut(measured, 25) - e.Celsius);
            if (miss > shortcut) (shortcut, at) = (miss, e.Celsius);
        }
        entries += t.PrintedTable.Count; same += ok; worstV = Math.Max(worstV, dv); worstT = Math.Max(worstT, dt);
        Console.WriteLine($"{type}     {t.PrintedTable.Count,6} {ok,6}  {dv:F6}   {dt:E1}       {(type == 'B' ? "n/a" : $"{shortcut:F1} at {at} C")}");
    }
    Console.WriteLine($"TOTAL {entries} printed values, {same} reproduced; worst {worstV:F6} mV; there and back within {worstT:E1} C");

    var scanner = new Scanner();
    var rng = new Random(7);
    var k = new Thermocouple('K');
    double sum = 0, worst = 0; const int reads = 20000;
    for (var i = 0; i < reads; i++)
    {
        var tip = rng.NextDouble() * 1200; scanner.Simulate(1, tip);
        var miss = Math.Abs(scanner.ReadCelsius(1) - tip); sum += miss; worst = Math.Max(worst, miss);
    }
    Console.WriteLine($"Simulated type K channel, {reads} reads from 0 to 1200 C: mean miss {sum / reads:F3} C, worst {worst:F3} C");

    await using var server = new Server(scanner, 0); server.Start();
    const int clients = 8, each = 2500;
    var watch = Stopwatch.StartNew();
    var times = await Task.WhenAll(Enumerable.Range(0, clients).Select(async _ =>
    {
        using var c = new TcpClient(); await c.ConnectAsync("127.0.0.1", server.Port); c.NoDelay = true;
        using var r = new StreamReader(c.GetStream()); await using var w = new StreamWriter(c.GetStream()) { NewLine = "\n", AutoFlush = true };
        var ms = new double[each];
        for (var i = 0; i < each; i++) { var s = Stopwatch.GetTimestamp(); await w.WriteLineAsync("MEAS:TEMP? (@1:8)"); await r.ReadLineAsync(); ms[i] = Stopwatch.GetElapsedTime(s).TotalMilliseconds; }
        return ms;
    }));
    var all = times.SelectMany(x => x).Order().ToArray();
    Console.WriteLine($"{clients} programs at once, {all.Length} eight-channel scans: {all.Length / watch.Elapsed.TotalSeconds:F0} scans/s, median {all[all.Length / 2]:F2} ms, 99th percentile {all[(int)(all.Length * .99)]:F2} ms");
}
