# SAIN.Burst build project

Rebuilds `References/SAIN.Burst.dll` and `References/SAIN.Burst_win_x86_64.dll` after any change under `SAIN.Burst/`. Needs Unity 2022.3.43f1, the same version as the SPT client. Commit both files together, since the native library only matches the managed assembly from the same build.

```bash
"/c/Program Files/Unity 2022.3.43f1/Editor/Unity.exe" -batchmode -quit -nographics -projectPath SAIN.Burst.Unity -executeMethod SAIN.BurstBuild.SAINBurstBuild.Build -logFile SAIN.Burst.Unity/Logs/burst-build.log
```
