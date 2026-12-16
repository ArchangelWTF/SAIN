using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using SAIN.Components;

var dir = Directory.CreateTempSubdirectory("sain-cpu-");
try
{
    BepInEx.Paths.BepInExRootPath = dir.FullName;
    using var capture = new RaidCpuCapture();
    Disabled(capture,100_000);
    var timer = Stopwatch.StartNew();
    long allocated = GC.GetAllocatedBytesForCurrentThread();
    Disabled(capture,1_000_000);
    allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
    timer.Stop();
    if (allocated != 0 || Directory.EnumerateFileSystemEntries(dir.FullName).Any())
        throw new Exception($"Disabled capture allocated {allocated} bytes or wrote a file in {dir}");
    Console.WriteLine($"1,000,000 disabled calls: {timer.Elapsed.TotalMilliseconds:F2} ms, {allocated} bytes");
    capture.Tick(true, "cpu-probe");
    var file = Directory.GetFiles(dir.FullName, "*.jsonl", SearchOption.AllDirectories).Single();
    using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
    using var header = JsonDocument.Parse(reader.ReadLine()!);
    var data = header.RootElement;
    if (data.GetProperty("processId").GetInt32() != Environment.ProcessId || data.GetProperty("stage").GetString() != "performance-start") throw new Exception("Wrong process");
    if (OperatingSystem.IsWindows())
    {
        uint native = data.GetProperty("mainThreadId").GetUInt32();
        if (native != Native.GetCurrentThreadId()) throw new Exception("Wrong thread");
        using var self = Process.GetCurrentProcess();
        var live = self.Threads.Cast<ProcessThread>().Single(t => t.Id == native);
        var before = live.TotalProcessorTime;
        var until = Stopwatch.StartNew();
        while (until.ElapsedMilliseconds < 120) Thread.SpinWait(250);
        using var again = Process.GetCurrentProcess();
        if (again.Threads.Cast<ProcessThread>().Single(t => t.Id == native).TotalProcessorTime <= before)
            throw new Exception("CPU time did not advance on reported thread");
    }
    else if (data.GetProperty("mainThreadId").GetUInt32() != 0) throw new Exception("Unexpected Windows thread");
    capture.Tick(false, "cpu-probe");
    if (File.ReadAllLines(file).Length != 2 || !File.ReadLines(file).Last().Contains("performance-end")) throw new Exception("Missing flush");
    capture.Tick(true, "cpu-probe");
    capture.Dispose();
    if (Directory.GetFiles(dir.FullName, "*.jsonl", SearchOption.AllDirectories).Length != 2) throw new Exception("Restart overwrote previous capture");
    Console.WriteLine("R135: native Unity caller, process/thread CPU accounting, disk flush and restart passed.");
}
finally { dir.Delete(true); }

[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
static void Disabled(RaidCpuCapture capture,int iterations)
{
    for(int i=0;i<iterations;i++) capture.Tick(false,"cpu-probe");
}

static class Native { [DllImport("kernel32.dll")] internal static extern uint GetCurrentThreadId(); }

namespace BepInEx { static class Paths { internal static string BepInExRootPath; } }
namespace UnityEngine { static class Time { internal static float realtimeSinceStartup => 1; } }
namespace SAIN { static class Logger { internal static void LogWarning(string message) => Console.Error.WriteLine(message); } }
