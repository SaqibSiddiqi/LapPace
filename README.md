# LapPace
Compare iRacing laps from Garage 61 CSV files and get live audio coaching.

## Features
| Feature | What it does |
|---|---|
| Lap comparison | Your lap (blue) against a reference (orange), with driver, car, track and time from the file name |
| Track map | Full lap: red = losing time, green = gaining. Sector: racing lines, red = braking, green = throttle |
| Charts | Speed, steering, throttle, brake, gear and time gap with a shared hover cursor |
| Sector table | Time lost, minimum speeds, top tip and all tips; click a row to zoom |
| Live coach | Beeps, spoken calls, tips and encouragement |
| Live laps | Clean laps are saved to `Documents\LapPace\<date>` and replace your lap on screen |

## Options
- **Faster lap becomes reference:** a clean live lap quicker than the reference replaces it until you load another or restart the app.
- **Delete live laps:** moves the coach's saved laps to the Recycle Bin.
- **Voice:** choose any installed Windows speech voice.

## Pace notes
Switch **Tips** to **Pace notes** to hear your own calls. Right-click the map or a chart to add a note at that spot, or press **Edit pace notes**.

- A name is read as typed (`Back straight`), a number as `Turn 4`, and a blank uses the note's order on the lap.
- Each note is read about 4 seconds before its position, so place it at the braking point or corner entry.
- In this mode you still get beeps, lap deleted and best lap messages. Tips, braking calls and praise are silent.
- Notes are saved per track in `Documents\LapPace\notes`.

## Sector splits
- Shift + right-click the map or a chart to add a split, or to remove one close by.
- You can also type them as percentages and press **Apply / full lap**.
- Splits are saved per track in `Documents\LapPace\splits`.
- Put a split on the straight just before a braking zone, so the whole corner stays in one sector.

## Screenshots
<!-- Put images in docs/images with these names -->
![Full lap](docs/images/full-lap.png)
![Sector view](docs/images/sector.png)
![Coach levels](docs/images/levels.png)

## Setup
Extract the EXE form the LapPace.rar

Live laps reuse the reference's GPS positions, so they don't show your own racing line.

## Build a release
In the project folder, run this in **View > Terminal**:

```
dotnet publish LapPace.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

`publish\LapPace.exe` runs on 64-bit Windows without installing .NET. Zip the whole `publish` folder and attach it under **Releases > Draft a new release** on GitHub.

## Coach levels
| | Track Walk | Acclimatization | Memory | Assist |
|---|---|---|---|---|
| Braking beep | Yes | Yes | Yes | Yes |
| Call before braking | Gear and speed | Gear and speed | Gear | Gear |
| Tips | All, every losing sector | 1 per losing sector | 2 biggest losses | None |
| Apex speed feedback | No | Yes | No | No |
| Sector praise | No | Yes | On the 2 tips | No |
| Lap deleted / best lap | No (laps not kept) | Yes | Yes | Yes |

Messages are never cut off. Priority: lap messages, braking calls, tips, praise.

## Tips and firing conditions
Listed in priority order. "More" or "later" means compared with the reference. 0.3% of a lap is 6 samples.

| Tip | Fires when |
|---|---|
| Brake later / earlier | Braking starts over 0.3% of the lap earlier / later |
| No need to brake here | You brake, the reference doesn't |
| Carry more minimum speed | Minimum speed over 4 km/h lower |
| Release the brake more slowly | Peak-to-release over 0.3 s shorter |
| Get back on throttle earlier | 20% throttle after the apex over 0.3% later |
| More full throttle | Full-throttle share over 15 points lower |
| No second lift | You drop throttle by 25 points after picking it up, reference doesn't |
| Improve exit speed | Sector exit over 5 km/h slower |
| Less coasting | Over 0.3 s more with neither pedal |
| Brake more gently / harder | Peak brake over 10 points higher / lower |
| Too much ABS | Over 0.3 s more ABS |
| Try gear N | Lowest gear differs |
| Turn in later / earlier | 20° of steering over 0.3% earlier / later |
| Less steering | Maximum angle over 15° more |
| Smoother hands | Total steering movement over 40° more |
| Unwind the wheel | Over 0.3 s more above 80% throttle and 45° steering |
| Don't overlap pedals | Over 0.3 s more brake and throttle together |
| You arrive slower | Sector entry over 5 km/h slower |

Spoken and table tips only appear for sectors losing 0.05 s or more.

## Suggest or add a tip
Add one line to `TipRules.cs` (its position sets priority) and one row above:

```csharp
(x => x.Max(x.Me.Speed) < x.Max(x.Ref.Speed) - 5, x => "Lower top speed here"),
```
