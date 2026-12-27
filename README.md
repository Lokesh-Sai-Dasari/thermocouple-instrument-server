# thermocouple-instrument-server

A thermocouple is the most common industrial temperature sensor: two different metal wires joined at the tip, which produce a few thousandths of a volt that depend on how hot the tip is. This C# project turns that voltage into a temperature, checks the conversion against every value in the official tables, and serves it the way a bench instrument does, as text commands over a network socket.

Built with AI pair-programming (Claude Code); I reviewed and ran it.

The scanner is **simulated**. No hardware was used: channels get a set temperature, and the code adds noise and rounding like a real converter would.

## What it found

- **The conversion reproduces all 12,026 values** in NIST's printed tables for the eight standard sensor types, to the last printed digit. Turning a voltage back into a temperature returns the starting temperature to within 0.0000001 °C.
- **A common shortcut is wrong by up to 15 °C.** The sensor only measures the *difference* between its tip and its terminals, so the terminal temperature has to be added back. Adding it in degrees looks right but is not, because the voltage does not rise evenly with temperature. With terminals at 25 °C the error reaches 4.3 °C for type K and 15.1 °C for type R. It has to be added as a voltage.
- **A broken wire never looks like a reading.** It returns `9.9E37`, the value bench instruments use for "no valid measurement".

## How it is put together

| Part | What it does |
|---|---|
| `src/Thermo` | Reads NIST's published files, computes voltage from temperature, and inverts it by bisection on the exact curve |
| `src/Instrument` | The simulated scanner, a parser for SCPI (the text language most bench instruments speak) and an async TCP server |
| `tests/Tests` | 28 xUnit tests, including every printed table value |

Mistakes in a command go to an error queue that the program reads with `SYST:ERR?`, as on a real instrument, and each connection has its own queue.

## Run it (needs the .NET 10 SDK)

```
dotnet test
dotnet run --project src/Instrument               # server on 127.0.0.1:5025
dotnet run -c Release --project src/Instrument -- --report
```

```
> *IDN?
> SENS:TEMP:TYPE T,(@2)
> MEAS:TEMP? (@1,3:5)
> SYST:ERR?
```

## Limits

Type B sensors give almost no voltage near room temperature and their curve doubles back there, so voltage-to-temperature starts at 50 °C for that type. The server listens only on this computer and has no login.

Tables: NIST ITS-90 Thermocouple Database (Standard Reference Database 60), public data of the US government.
