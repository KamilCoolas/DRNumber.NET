using System.Text.Json.Serialization;

namespace DRNumber.Playground;

[JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class OutputJsonContext : JsonSerializerContext;
