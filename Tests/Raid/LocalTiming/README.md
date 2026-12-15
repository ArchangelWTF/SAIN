# Local raid frame timings

Build this optional BepInEx test plugin with "dotnet build -c Release -p:SptRoot=<SPT folder>".
Install only SAIN.LocalTiming.dll next to the client plugin. It is separate from the release.
Enable the SAIN external CPU capture option before loading a raid. Disable the option or remove
the test plugin to stop profiling. No external sampling process is needed for these CSVs.

A folder under BepInEx/SAIN/Performance starts with the tactical journal ID. The manifest lists
the Harmony probes and skipped targets. The selection follows the Factory comparison fixture.
SAIN main time is the union of measured main-thread callback intervals, in milliseconds.
Nested callbacks are charged once. Self time excludes timed children. Unhooked entry points and
worker jobs are outside the sample. Probing adds overhead, including a one-time patch cost when
capture starts. Compare instrumented runs with equivalent probes and settings.

Run "python summarize.py <capture folder> --orbit <matching ORBIT performance JSONL>" to separate
the first two minutes of gameplay from the whole raid. Without that optional file the summary
covers the entire capture, including loading. The ORBIT trace contains slow frames only.
Per-method totals cover the complete capture and include frequent low-cost calls.

For frames lasting at least 100 ms or using at least 10 ms of measured SAIN time,
`sain-hitches.csv` lists the methods costing at least 0.1 ms of self time on that frame.
Join it to `sain-frames.csv` by frame number. The file omits smaller costs, so use the frame
total for comparisons. An empty elapsed time means the following rendered frame was unavailable.
Use a concurrent player loop capture to investigate time outside the measured callbacks.
Pass its `frames.csv` with `--telemetry` to print the longest timed Unity stage and the
collection count beside the main-thread costs. Supply files from the same game session.
Update-to-update intervals can straddle two rendered frames. Stage timings include callbacks,
and a collection count does not measure the duration of a pause.
