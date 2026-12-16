using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using BepInEx.Logging;
using SAIN.Interop;

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidDataException(message);
}

var path = args.Length > 0 ? Path.GetFullPath(args[0]) :
    Path.GetFullPath("../../../../../../Build/BepInEx/plugins/SAIN/SAIN.dll", AppContext.BaseDirectory);
var client = Assembly.Load(File.ReadAllBytes(path));
Require(client.GetName().Name == "SAIN", "Expected the production SAIN client");
Require(!client.GetReferencedAssemblies().Any(a => a.Name!.Contains("Fika")), "Solo client references Fika");
Require(!Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "*Fika*.dll").Any(), "Loose Fika DLL in SAIN");

var log = new ManualLogSource();
using (var solo = new EmbeddedFika())
{
    solo.Start(false, false, log);
    solo.Update();
}
Require(log.Errors == 0 && log.Warnings == 0, "Solo tried to load the transport");
using (var legacy = new EmbeddedFika())
{
    legacy.Start(true, true, log);
    legacy.Start(true, false, log);
    legacy.Update();
}
Require(log.Errors == 0 && log.Warnings == 1, "Duplicate transport started with the legacy plugin");

// This test assembly deliberately has no embedded resource. Failed startup must stay isolated.
using (var missing = new EmbeddedFika())
{
    missing.Start(true, false, log);
    missing.Start(true, false, log);
    missing.Update();
}
Require(log.Errors == 1, "A missing transport must report one startup failure");

using var stream = client.GetManifestResourceStream("SAIN.Fika.Integration.dll")
    ?? throw new InvalidDataException("Missing embedded Fika resource");
using var pe = new PEReader(stream);
var metadata = pe.GetMetadataReader();
Require(metadata.GetString(metadata.GetAssemblyDefinition().Name) == "SAIN.Fika.Integration", "Wrong transport");
var references = metadata.AssemblyReferences.Select(metadata.GetAssemblyReference)
    .ToDictionary(a => metadata.GetString(a.Name));
Require(references.ContainsKey("Fika.Core") && references["SAIN"].Version == client.GetName().Version,
    "The transport must use Fika Core and the matching SAIN contract");
var bridge = metadata.TypeDefinitions.Select(metadata.GetTypeDefinition)
    .Single(t => metadata.GetString(t.Namespace) == "SAIN.FikaInterop" && metadata.GetString(t.Name) == "DoorBridge");
Require(bridge.GetInterfaceImplementations().Select(metadata.GetInterfaceImplementation)
    .Any(i => i.Interface.Kind == HandleKind.TypeReference &&
              metadata.GetString(metadata.GetTypeReference((TypeReferenceHandle)i.Interface).Name) == "IFikaBridge"),
    "Missing typed bridge entry point");
Console.WriteLine($"PASS: optional Fika transport {metadata.GetGuid(metadata.GetModuleDefinition().Mvid)}, solo, legacy and failed startup.");

namespace BepInEx.Logging
{
    public sealed class ManualLogSource
    {
        public int Errors, Warnings;
        public void LogError(object message) => Errors++;
        public void LogWarning(object message) => Warnings++;
        public void LogInfo(object message) { }
    }
}
