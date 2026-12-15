using System.Collections;
using SAIN.Plugin;

var example = typeof(Example);
if (ClientWarmup.IsCandidate(example.TypeInitializer) ||
    ClientWarmup.IsCandidate(example.GetMethod(nameof(Example.Generic))) ||
    ClientWarmup.IsCandidate(example.GetProperty(nameof(Example.State)).GetMethod) ||
    ClientWarmup.IsCandidate(typeof(IEnumerator).GetMethod(nameof(IEnumerator.MoveNext))) ||
    !ClientWarmup.IsCandidate(example.GetConstructor(Type.EmptyTypes)) ||
    !ClientWarmup.IsCandidate(example.GetMethod(nameof(Example.Act))))
    throw new Exception("Invalid method selection.");

int failures = 0;
var prepare = ClientWarmup.Prepare([example, typeof(IEnumerator)], ex => throw ex);
if (!prepare.MoveNext() || prepare.Current != null) throw new Exception("Missing startup yield.");
while (prepare.MoveNext()) { }
if (Probe.Calls != 0) throw new Exception("Warmup must not execute game code.");
var invalid = ClientWarmup.Prepare([null], _ => failures++);
if (!invalid.MoveNext() || failures != 0 || invalid.MoveNext() || failures != 1)
    throw new Exception("Failed warmup must fall back to normal compilation.");
Console.WriteLine("Client warmup passed.");

static class Probe { internal static int Calls; }

class Example
{
    static Example() => Probe.Calls++;
    public Example() => Probe.Calls++;
    public int State => ++Probe.Calls;
    public void Act() => Probe.Calls++;
    public void Generic<T>() => Probe.Calls++;
    public IEnumerator Scan() { Probe.Calls++; yield return null; }
}
