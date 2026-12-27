using System.Net.Sockets;
using Instrument;
using Thermo;

namespace Tests;

public class ThermoTests
{
    public static TheoryData<char> Types => [.. "BEJKNRST"];

    [Theory, MemberData(nameof(Types))]
    public void Every_printed_value_is_reproduced(char type)
    {
        var t = new Thermocouple(type);
        Assert.True(t.PrintedTable.Count > 600);
        Assert.Equal(t.Low, t.PrintedTable[0].Celsius);
        Assert.All(t.PrintedTable, e => Assert.InRange(Math.Abs(t.Millivolts(e.Celsius) - e.Millivolts), 0, 0.0005 + 1e-9));
    }

    [Theory, MemberData(nameof(Types))]
    public void Voltage_and_back_returns_the_same_temperature(char type)
    {
        var t = new Thermocouple(type);
        for (var c = t.InverseLow; c <= t.High; c += 0.7) Assert.Equal(c, t.Celsius(t.Millivolts(c)), 6);
    }

    [Fact]
    public void Terminal_correction_is_added_as_a_voltage()
    {
        var k = new Thermocouple('K');
        var measured = k.Millivolts(800) - k.Millivolts(25);
        Assert.Equal(800, k.Compensated(measured, 25), 6);
        Assert.True(Math.Abs(k.Shortcut(measured, 25) - 800) > 0.5);
    }

    [Fact]
    public void Out_of_range_is_refused()
    {
        var k = new Thermocouple('K');
        Assert.Throws<ArgumentOutOfRangeException>(() => k.Millivolts(1500));
        Assert.Throws<ArgumentOutOfRangeException>(() => k.Millivolts(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => k.Celsius(90));
        Assert.Throws<ArgumentException>(() => new Thermocouple('Q'));
    }
}

public class ScpiTests
{
    static (Scanner, ScpiSession) Make() { var s = new Scanner(); return (s, new ScpiSession(s)); }

    [Fact]
    public void Reads_a_list_of_channels()
    {
        var (s, scpi) = Make();
        s.Simulate(1, 100); s.Simulate(3, 300); s.Simulate(4, 400);
        var v = scpi.Handle("meas:temp? (@1,3:4)")!.Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(3, v.Length);
        Assert.InRange(v[0], 99.8, 100.2); Assert.InRange(v[1], 299.8, 300.2); Assert.InRange(v[2], 399.8, 400.2);
    }

    [Fact]
    public void A_broken_wire_never_looks_like_a_temperature()
    {
        var (s, scpi) = Make();
        s.Simulate(2, 25, broken: true);
        Assert.Equal("+9.900000E+37", scpi.Handle("MEAS:TEMP? (@2)"));
        Assert.Equal("+9.900000E+37", scpi.Handle("MEAS:VOLT? (@2)"));
    }

    [Theory]
    [InlineData("NONSENSE", "-113")]
    [InlineData("MEAS:TEMP? (@9)", "-222")]
    [InlineData("MEAS:TEMP? (@0:2)", "-222")]
    [InlineData("MEAS:TEMP?", "-109")]
    [InlineData("MEAS:TEMP? (@x)", "-102")]
    [InlineData("SENS:TEMP:TYPE Q,(@1)", "-224")]
    public void Mistakes_go_to_the_error_queue(string command, string code)
    {
        var (_, scpi) = Make();
        Assert.Null(scpi.Handle(command));
        Assert.StartsWith(code, scpi.Handle("SYST:ERR?"));
        Assert.StartsWith("0,", scpi.Handle("SYST:ERR?"));
    }

    [Fact]
    public void Changing_the_sensor_type_changes_only_that_channel()
    {
        var (_, scpi) = Make();
        scpi.Handle("SENS:TEMP:TYPE T,(@2)");
        Assert.Equal("K,T,K", scpi.Handle("SENS:TEMP:TYPE? (@1:3)"));
    }

    [Fact]
    public async Task Two_programs_have_separate_error_queues_over_tcp()
    {
        await using var server = new Server(new Scanner(), 0);
        server.Start();
        using var a = new TcpClient(); using var b = new TcpClient();
        await a.ConnectAsync("127.0.0.1", server.Port); await b.ConnectAsync("127.0.0.1", server.Port);
        async Task<string?> Ask(TcpClient c, string text) { await c.GetStream().WriteAsync(System.Text.Encoding.ASCII.GetBytes(text)); return await new StreamReader(c.GetStream(), leaveOpen: true).ReadLineAsync(); }
        Assert.StartsWith("-113", await Ask(a, "BAD\r\nSYST:ERR?\r\n"));
        Assert.StartsWith("0,", await Ask(b, "SYST:ERR?\n"));
    }
}
