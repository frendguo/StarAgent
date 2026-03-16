using System.Text.Json;

namespace StarAgent.Tools;

internal static class ParameterConverter
{
    public static int ToInt(object? value, int defaultValue)
    {
        return value switch
        {
            int i => i,
            long l => (int)l,
            double d => (int)d,
            string s when int.TryParse(s, out var parsed) => parsed,
            JsonElement je when je.ValueKind == JsonValueKind.Number && je.TryGetInt32(out var i) => i,
            _ => defaultValue
        };
    }

    public static bool ToBool(object? value)
    {
        return value switch
        {
            bool b => b,
            string s => bool.TryParse(s, out var parsed) && parsed,
            JsonElement je when je.ValueKind == JsonValueKind.True => true,
            _ => false
        };
    }
}
