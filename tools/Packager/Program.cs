// Usage: Packager <directory of osu.Game.Resources.dll> <startup order file> <output directory>
//
// Prepares everything the game loads which isn't code:
//
//   resources/index.json   where to find each file
//   resources/<hash>.<n>   the files themselves, split into parts to download separately
//   osu.Game.Resources.dll the assembly which the files have been removed from
//
// Files are ordered such that those needed to start the game come first.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Mono.Cecil;
using osu.Framework.Graphics.Web;
using osu.Framework.IO.Stores;

const int part_size = 2 << 20;

string input = args[0];
string[] startup = File.ReadAllLines(args[1]);
string output = args[2];
string assemblyPath = Path.Combine(input, "osu.Game.Resources.dll");
string partsDirectory = Path.Combine(output, "resources");

// Only used by online features and events, neither of which exist here.
string[] excluded =
[
    "osu.Game.Resources.Samples.Multiplayer.",
    "osu.Game.Resources.Samples.DailyChallenge.",
    "osu.Game.Resources.Tracks.rankedplay",
    "osu.Game.Resources.Tracks.christmas",
];

if (Directory.Exists(partsDirectory))
    Directory.Delete(partsDirectory, true);
Directory.CreateDirectory(partsDirectory);

var files = new Dictionary<string, byte[]>();

// Shaders
var resourceAssembly = System.Reflection.Assembly.LoadFrom(Path.GetFullPath(assemblyPath));
var resources = new ResourceStore<byte[]>();
resources.AddStore(new DllResourceStore(typeof(DllResourceStore).Assembly));
resources.AddStore(new NamespacedResourceStore<byte[]>(new DllResourceStore(typeof(DllResourceStore).Assembly), "Resources"));
resources.AddStore(new DllResourceStore(resourceAssembly));

string shaderDirectory = Path.Combine(output, "shaders");
if (Directory.Exists(shaderDirectory))
    Directory.Delete(shaderDirectory, true);
var (shaderCount, unusable) = ShaderPrecompiler.Run(resources, shaderDirectory);
Console.WriteLine($"Compiled {shaderCount} shaders.");
if (unusable.Length > 0)
    Console.WriteLine($"warning: These shaders failed to compile: {string.Join(", ", unusable)}");
foreach (string file in Directory.GetFiles(shaderDirectory))
    files.Add($"shaders/{Path.GetFileName(file)}", File.ReadAllBytes(file));

// Translations
foreach (string file in Directory.GetFiles(input, "osu.Game.Resources.resources.dll", SearchOption.AllDirectories))
    files.Add($"satellites/{Path.GetFileName(Path.GetDirectoryName(file))}/osu.Game.Resources.resources.dll", File.ReadAllBytes(file));

// Everything else
using (var assembly = AssemblyDefinition.ReadAssembly(assemblyPath))
{
    foreach (var resource in assembly.MainModule.Resources.OfType<EmbeddedResource>().ToArray())
    {
        // English text, accessed through ResourceManager.
        if (resource.Name.EndsWith(".resources", StringComparison.Ordinal))
            continue;

        assembly.MainModule.Resources.Remove(resource);
        if (!excluded.Any(e => resource.Name.StartsWith(e, StringComparison.Ordinal)))
            files.Add(resource.Name, resource.GetResourceData());
    }

    string outputAssembly = Path.Combine(output, "osu.Game.Resources.dll");
    using var assemblyBytes = new MemoryStream();
    assembly.Write(assemblyBytes);
    byte[] newBytes = assemblyBytes.ToArray();
    if (!File.Exists(outputAssembly) || !File.ReadAllBytes(outputAssembly).AsSpan().SequenceEqual(newBytes))
        File.WriteAllBytes(outputAssembly, newBytes);
}

var order = startup.Where(n => n.Length > 0).Distinct().Select((name, index) => (name, index)).ToDictionary(x => x.name, x => x.index);
var sorted = files.OrderBy(f => order.GetValueOrDefault(f.Key, int.MaxValue)).ThenBy(f => f.Key, StringComparer.Ordinal).ToArray();

long startupSize = 0, position = 0;
var index = new Dictionary<string, long[]>();
using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
hash.AppendData(BitConverter.GetBytes(part_size));

foreach (var (name, data) in sorted)
{
    index[name] = [position, data.Length];
    position += data.Length;
    hash.AppendData(data);
    if (order.ContainsKey(name))
        startupSize = position;
}

string id = Convert.ToHexStringLower(hash.GetHashAndReset())[..12];
long compressedTotal = 0, compressedStartup = 0;
int startupParts = (int)((startupSize + part_size - 1) / part_size);

using (var combined = new MemoryStream((int)position))
{
    foreach (var (_, data) in sorted)
        combined.Write(data);

    for (int i = 0; i * (long)part_size < position; i++)
    {
        int length = (int)Math.Min(part_size, position - i * (long)part_size);
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            gzip.Write(combined.GetBuffer(), i * part_size, length);
        byte[] part = compressed.ToArray();
        File.WriteAllBytes(Path.Combine(partsDirectory, $"{id}.{i}"), part);
        compressedTotal += part.Length;
        if (i < startupParts)
            compressedStartup += part.Length;
    }
}

File.WriteAllText(Path.Combine(partsDirectory, "index.json"), JsonSerializer.Serialize(new { id, partSize = part_size, size = position, startupSize, files = index }));
Console.WriteLine($"Packed {files.Count} files, {position / 1e6:F1} MB ({compressedTotal / 1e6:F1} MB compressed), of which {startupSize / 1e6:F1} MB ({compressedStartup / 1e6:F1} MB compressed) are needed to start.");
