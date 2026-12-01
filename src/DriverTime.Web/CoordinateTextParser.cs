using System.Globalization;

namespace DriverTime.Web;

public static class CoordinateTextParser
{
    public static bool TryParse(string? value, out double? coordinate)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            coordinate = null;
            return true;
        }

        var parsed = double.TryParse(
            value,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var result);
        coordinate = parsed ? result : null;
        return parsed;
    }
}
