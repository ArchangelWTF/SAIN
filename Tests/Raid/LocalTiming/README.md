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
