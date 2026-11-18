# Damage distribution checks

Run from the Unity project root with .NET 8 SDK after Unity has restored its package cache:

```powershell
dotnet run --project Tools/BomRenderer/Tests/BomDamageTests.csproj
```

The runner links the actual production damage plan and HUD state model, uses Unity's cached Newtonsoft DLL,
and loads both exported fighter manifests. It never connects to BE, opens a match or changes Unity scenes.

Checks cover total conservation, rounding, HP/Block separation, MISS, all BE/visual count ratios,
early/late/duplicate acknowledgements, concurrent heal/shield grants, interruption, snapshot reset,
legacy prediction and all 52 manifest entries. This does not verify native animation playback in a live match.
Additional contract checks cover every BE slot, slot priority, separate greatsword pools, Ultimate/rescues,
status expiry, terminal HP, compact snapshots, next-match reset and duplicate/gap/stale event handling.
