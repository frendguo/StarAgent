using System.Text.Json.Serialization;

namespace StarAgent.Tools.Web;

/// <summary>
/// Common wrapper for all Felo API responses: { "status": 200, "code": "OK", "data": { ... } }
/// </summary>
internal class FeloResponse<T>
{
    [JsonPropertyName("data")]
    public T? Data { get; set; }
}
