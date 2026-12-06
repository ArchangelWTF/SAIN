using System.IO.Compression;
using System.Security.Cryptography;
using Newtonsoft.Json;
using RaidDiagnostics;

static class RetentionCases
{
    internal static void Verify()
    {
        var dir=Directory.CreateTempSubdirectory("sain-retention-");
        try
        {
            string key(int i) => i.ToString("x32");
            string journal(int i, string tail = ".jsonl") => Path.Combine(dir.FullName,key(i)+tail);
            string Write(int i,string tail=".jsonl")
            {
                string p=journal(i,tail);
                File.WriteAllText(p,new string((char)('a'+i%26),4096));
                File.SetCreationTimeUtc(p,new DateTime(2020,1,1).AddDays(i));
                return p;
            }
            for(int i=1;i<=27;i++) Write(i);
            var part=Write(4,".part0001.jsonl");
            var pin=journal(1)+".keep";
            File.WriteAllText(pin,"");
            var unknown=Path.Combine(dir.FullName,"keep-notes.jsonl");
            File.WriteAllText(unknown,"note");
            Directory.CreateDirectory(Path.Combine(dir.FullName,"protected"));
            File.WriteAllText(Path.Combine(dir.FullName,"protected","note"),"preserve");
            var engine=new RaidLogRetention(dir.FullName);
            if(engine.Plan().KeptRaids!=20 || new RaidLogRetention.Options().MaxBytes!=5_000_000_000L)
                throw new Exception("Defaults");
            using(var active=File.Open(journal(2),FileMode.Open,FileAccess.Write,FileShare.Read))
            {
                var report=engine.Run();
                if(report.ArchivedRaids!=5 || !File.Exists(journal(2)) || !File.Exists(journal(1))) throw new Exception("Active/pinned journals");
            }
            string archive=Directory.GetFiles(Path.Combine(dir.FullName,"archives"),"*"+key(4)+"*.zip").Single();
            File.WriteAllText(archive+".keep","");
            using(var zip=ZipFile.OpenRead(archive))
            using(var sr=new StreamReader(zip.GetEntry("retention.json")!.Open()))
            {
                var manifest=JsonConvert.DeserializeObject<RaidLogRetention.Manifest>(sr.ReadToEnd())!;
                if(manifest.Files.Count!=2) throw new Exception("Split raid");
                foreach(var f in manifest.Files)
                {
                    using var stream=zip.GetEntry(f.Path)!.Open();
                    if(f.Sha256!=Convert.ToHexString(SHA256.HashData(stream))) throw new Exception("Archive checksum");
                }
            }
            using var cancel=new CancellationTokenSource();
            cancel.Cancel();
            try { engine.Run(cancel.Token);throw new Exception("Cancelled run completed"); } catch(OperationCanceledException) { }
            if(!File.Exists(journal(2))) throw new Exception("Lost original during cancellation");
            // Interrupt an actual run between two separately owned raid groups.
            for (int i = 28; i <= 30; i++) Write(i);
            using var interrupt = new CancellationTokenSource();
            int completed = 0;
            var interrupted = new RaidLogRetention(dir.FullName, progress: message => { completed++; interrupt.Cancel(); });
            try { interrupted.Run(interrupt.Token); throw new Exception("Interrupted run completed"); } catch (OperationCanceledException) { }
            if (completed != 1 || !File.Exists(journal(8)) || !File.Exists(journal(27))) throw new Exception("Interrupted run touched subsequent journals");
            var quota=new RaidLogRetention(dir.FullName,new(){MaxBytes=1,KeepRaids=20}).Run();
            if(quota.PurgedArchives==0 || !File.Exists(unknown) || !File.Exists(archive) || !File.Exists(journal(27))) throw new Exception("Quota removed protected data");
            // Fail the final rename after verified compression. No original may disappear.
            File.Delete(pin);
            foreach(var file in Directory.GetFiles(Path.Combine(dir.FullName,"archives"))) File.Delete(file);
            Directory.Delete(Path.Combine(dir.FullName,"archives"));
            File.WriteAllText(Path.Combine(dir.FullName,"archives"),"cannot create directory");
            var failed=engine.Run();
            if(failed.Warnings.Count==0 || !File.Exists(journal(1))) throw new Exception("Write failure lost data");
        }
        finally { dir.Delete(true); }
        Console.WriteLine("Retention: native split journals, defaults, SHA-256, active writer, pin, cancellation, quota and storage failure passed.");
    }
}
