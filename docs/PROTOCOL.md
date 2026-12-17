# USB commands of the upgraded Antuino

57600 baud, 8N1, one command per line, ended by a line feed. Every command answers `OK`, data, or `ERR,` and a reason.

| Command | What it does | Reply |
|---|---|---|
| `?` | Who are you | `ID,VU3INI-ANTUINO,3.0.0` |
| `R` | One reading | `R,hz,mode,value x100,SWR x100,outside signal 0/1,supply mV,span index` |
| `F<hz>` | Set frequency, 20000 to 499999999 | `OK` |
| `M<0-2>` | 0 SWR, 1 PWR, 2 SNA | `OK` |
| `B<0-12>` | Jump to a ham band, 160 m to 70 cm | `OK` |
| `P<0-8>` | Span, 25M to 5K | `OK` |
| `S<first>,<step>,<count>` | Sweep, 2 to 1001 points | `S,BEGIN`, `D,index,value x100` ..., `S,END` |
| `X` | Stop a sweep | `S,STOPPED` |
| `G` | Read the calibration | `G,source,crystal Hz,trim,image rejection,15 open levels in 0.1 mV` |
| `CO`, `CS` | Calibrate open, then short | `C,point,hz,level` ..., `OK` |
| `K<800-1250>` | dB trim, 1000 is none | `OK` |
| `T<hz>` | Crystal frequency | `OK` |
| `I<0-1>` | Image rejection in PWR mode | `OK` |

The value is return loss in dB in SWR mode and dBm in the other two.
