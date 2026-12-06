using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FlyleafLib.ChickenRice;

/// <summary>Content of the "&lt;package&gt;.zip.manifest" file shipped with every split release package.</summary>
public sealed record ChickenRiceManifest(
    string Name,
    string Sha256,
    long Size,
    long ChunkSize,
    string[] Chunks);

public static class ChickenRiceManifestParser
{
    /// <exception cref="FormatException">The manifest is missing or has invalid fields.</exception>
    public static ChickenRiceManifest Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new FormatException("Empty manifest");

        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;

        string name = root.GetProperty("name").GetString() ?? "";
        string hash = root.GetProperty("hash").GetString() ?? "";
        long size = root.GetProperty("size").GetInt64();
        long chunkSize = root.GetProperty("chunk_size").GetInt64();
        string[] chunks = root.GetProperty("chunks").EnumerateArray()
            .Select(e => e.GetString() ?? "")
            .ToArray();

        if (name.Length == 0)
            throw new FormatException("Invalid manifest name");
        if (!Regex.IsMatch(hash, "^[0-9a-fA-F]{64}$"))
            throw new FormatException("Invalid manifest hash");
        if (size <= 0 || chunkSize <= 0 || chunks.Length == 0)
            throw new FormatException("Invalid manifest sizes");
        if (chunks.Any(string.IsNullOrWhiteSpace))
            throw new FormatException("Invalid manifest chunk name");
        if (size <= chunkSize * (chunks.Length - 1))
            throw new FormatException("Manifest size does not match its chunks");

        return new ChickenRiceManifest(name, hash, size, chunkSize, chunks);
    }
}
