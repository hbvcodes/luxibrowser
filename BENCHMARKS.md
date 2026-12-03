# Beta idle measurements

Windows 11 x64 build 26200, Intel Core i7-12700KF (20 logical processors), WebView2 Evergreen 158.0.4370.45. Measured with the installed x64 Release build on 3 December 2026.

| Browser | Restored or opened tabs | Median time to window | Median working set | Median idle CPU |
| --- | ---: | ---: | ---: | ---: |
| Luxi Low Memory | 1 | 478 ms | 453.5 MiB | 0.000% |
| Luxi Low Memory | 6 | 445 ms | 433.0 MiB | 0.000% |
| Opera | 1 | 335 ms | 1,180.0 MiB | 0.000% |
| Opera | 6 | 332 ms | 1,491.4 MiB | 0.000% |

Three launches per scenario with fresh isolated profiles and the same Example Domain URL set. Luxi opened one live view after startup in both scenarios. The five additional tabs in the six-tab run remained unloaded records. Opera received all six URLs at launch. Its renderer lifecycle and page readiness were not independently measured.

Window time is wall-clock time until a native main window appears. RAM is the sum of the process tree’s working sets after a six-second settling period and a three-second sampling interval, so shared pages may be counted more than once. CPU is the change in cumulative processor time for processes present at both samples, normalized to total system capacity. A median of 0.000% records no measurable CPU change in that short interval. These results reflect different startup policies and a light workload. They do not establish sustained or like-for-like RAM savings.

Edge was unavailable on the test machine. Heavy pages, media, repeated unload and reload, and longer CPU sampling remain unmeasured.

```powershell
./tools/Measure-Idle.ps1 -Luxi 'C:\path\to\LuxiBrowser.exe' -Opera 'C:\path\to\opera.exe'
```
