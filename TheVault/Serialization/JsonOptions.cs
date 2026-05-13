namespace TheVault.Serialization;

public static class JsonOptions
{
    public static readonly JsonSerializerOptions Pretty = new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = null
    };

    public static readonly JsonSerializerOptions Compact = new JsonSerializerOptions
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = null
    };
}
