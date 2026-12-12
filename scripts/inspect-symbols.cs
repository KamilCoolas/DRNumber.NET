using System.Buffers.Binary;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Security.Cryptography;

if (args.Length != 2) throw new ArgumentException("Supply the portable PDB and library source paths.");
using var file = File.OpenRead(args[0]);
using var provider = MetadataReaderProvider.FromPortablePdbStream(file);
var pdb = provider.GetMetadataReader();
var embeddedSource = new Guid("0e8a571b-6926-466e-b4ad-8ab04611f5fe");
var sourceLink = new Guid("cc110556-a091-4d38-9fec-25ab9a351a6a");
var sha256 = new Guid("8829d00f-11b8-4213-878b-770e8597ac16");
int embedded = 0, linked = 0;
foreach (var entry in pdb.CustomDebugInformation)
{
    var info = pdb.GetCustomDebugInformation(entry);
    var kind = pdb.GetGuid(info.Kind);
    if (kind == sourceLink) linked++;
    if (kind != embeddedSource) continue;

    if (info.Parent.Kind != HandleKind.Document)
        throw new InvalidDataException("Unexpected embedded source parent.");
    var document = pdb.GetDocument((DocumentHandle)info.Parent);
    var name = pdb.GetString(document.Name);
    if (!name.StartsWith("/_/src/DRNumber/", StringComparison.Ordinal))
        throw new InvalidDataException($"Unexpected source path {name}");

    var blob = pdb.GetBlobBytes(info.Value);
    int uncompressedSize = BinaryPrimitives.ReadInt32LittleEndian(blob);
    using var payload = new MemoryStream(blob, sizeof(int), blob.Length - sizeof(int));
    using var source = new MemoryStream();
    if (uncompressedSize == 0) payload.CopyTo(source);
    else
    {
        using var decompressor = new DeflateStream(payload, CompressionMode.Decompress);
        decompressor.CopyTo(source);
        if (uncompressedSize != source.Length) throw new InvalidDataException($"Wrong source size {name}");
    }
    if (pdb.GetGuid(document.HashAlgorithm) != sha256 ||
        !SHA256.HashData(source.ToArray()).AsSpan().SequenceEqual(pdb.GetBlobBytes(document.Hash)))
        throw new InvalidDataException($"Incorrect embedded source checksum {name}");
    var relativePath = name["/_/src/DRNumber/".Length..];
    if (!relativePath.StartsWith("obj/", StringComparison.Ordinal))
    {
        if (relativePath != Path.GetFileName(relativePath) ||
            !source.ToArray().AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(args[1], relativePath))))
            throw new InvalidDataException($"Source differs from checkout: {name}");
    }
    else
    {
        var generated = System.Text.Encoding.UTF8.GetString(source.ToArray());
        if (generated.Contains("/home/", StringComparison.Ordinal) ||
            generated.Contains(@"C:\Users\", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Local path in generated source.");
    }
    embedded++;
}
foreach (var handle in pdb.Documents)
{
    string path = pdb.GetString(pdb.GetDocument(handle).Name);
    if (!path.StartsWith("/_/src/DRNumber/", StringComparison.Ordinal))
        throw new InvalidDataException($"Unexpected document path {path}");
}
if (embedded != pdb.Documents.Count || embedded == 0 || linked != 0) throw new InvalidDataException("Unexpected package source provenance.");
Console.WriteLine($"PASS portable PDB documents={pdb.Documents.Count}, verified embedded sources={embedded}, Source Link records={linked}");
