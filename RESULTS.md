# Results

27 December 2026, Windows 11 laptop, .NET 10. `dotnet test`: 28 passed. `dotnet run -c Release --project src/Instrument -- --report`:

```
type  printed  match  worst mV   worst C back  shortcut worst C (terminals at 25 C)
B       1821   1821  0.000500   3.1E-011       n/a
E       1271   1271  0.000500   1.6E-009       6.5 at 533 C
J       1411   1411  0.000500   1.5E-011       5.2 at 812 C
K       1643   1643  0.000499   1.4E-011       4.3 at 1372 C
N       1571   1571  0.000500   2.2E-011       8.2 at 759 C
R       1819   1819  0.000500   9.5E-012       15.1 at 1398 C
S       1819   1819  0.000500   7.7E-012       13.3 at 1359 C
T        671    671  0.000500   1.8E-008       8.9 at 400 C
TOTAL 12026 printed values, 12026 reproduced; worst 0.000500 mV; there and back within 1.8E-008 C
Simulated type K channel, 20000 reads from 0 to 1200 C: mean miss 0.020 C, worst 0.097 C
8 programs at once, 20000 eight-channel scans: 23751 scans/s, median 0.30 ms, 99th percentile 1.32 ms
```

Speeds are for one laptop talking to itself and change a little from run to run.
