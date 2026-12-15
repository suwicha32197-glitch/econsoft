using System.Text.Json;
using System.Text.Json.Serialization;
using EconSoft.Core.Model;

namespace EconSoft.Interop;

/// <summary>
/// The engineer's own parts, kept outside any project so they can be reused in every project
/// (other PLC brands, company-standard parts, parts made from DXF). Stored as JSON.
/// </summary>
public sealed class CustomLibrary(string path)
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public string Path { get; } = path;

    public static string DefaultPath =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EconSoft", "custom-parts.json");

    public List<Part> Load()
    {
        if (!File.Exists(Path)) return [];
        try { return JsonSerializer.Deserialize<List<Part>>(File.ReadAllText(Path), Options) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>Adds or replaces (same part number) a part, then saves.</summary>
    public void Save(Part part, string? replacesPartNo = null)
    {
        var parts = Load();
        parts.RemoveAll(p => p.PartNo == part.PartNo || (replacesPartNo is not null && p.PartNo == replacesPartNo));
        parts.Add(part);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        File.WriteAllText(Path, JsonSerializer.Serialize(parts.OrderBy(p => p.Brand).ThenBy(p => p.PartNo).ToList(), Options));
    }

    public void Remove(string partNo)
    {
        var parts = Load();
        if (parts.RemoveAll(p => p.PartNo == partNo) > 0)
            File.WriteAllText(Path, JsonSerializer.Serialize(parts, Options));
    }
}
