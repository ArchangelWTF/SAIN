using SAIN.Components.CoverFinder;

var scan = new CoverScanResults<int>();
var readers = scan.Published;
int passed = 0;
void Expect(params int[] points)
{
    if (!ReferenceEquals(scan.Published, readers) || !readers.SequenceEqual(points))
        throw new Exception($"Expected [{string.Join(',', points)}], saw [{string.Join(',', readers)}]");
    passed++;
}

scan.Begin(null).Add(42);
Expect(42);
scan.Begin("first").Add(1);
Expect();
scan.Complete();
Expect(1);
var pending = scan.Begin("first");
pending.Add(2);
Expect(1);
pending.Add(3);
scan.Complete();
Expect(2, 3);
scan.Begin("first");
Expect(2, 3);
scan.Complete();
Expect();
scan.Begin("first").Add(4);
scan.Complete();
scan.Begin("second").Add(5);
Expect();
scan.Clear();
scan.Complete();
Expect();
scan.Begin("third").Add(6);
scan.Complete();
var native = scan.Begin(null);
Expect();
native.Add(7);
Expect(7);
scan.Complete();
Expect(7);
Console.WriteLine($"{passed} native cover publication checks passed.");
