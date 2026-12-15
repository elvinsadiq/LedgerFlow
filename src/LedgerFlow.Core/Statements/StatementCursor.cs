using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace LedgerFlow.Core.Statements;

public sealed record StatementCursor(DateTimeOffset PostedAt, Guid LineId)
{
    public string Encode() =>
        Base64Url.EncodeToString(Encoding.ASCII.GetBytes(
            $"{PostedAt.UtcTicks.ToString(CultureInfo.InvariantCulture)}:{LineId:N}"));

    public static bool TryParse(string? value, out StatementCursor? cursor)
    {
        cursor = null;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 128)
        {
            return false;
        }

        byte[] bytes;
        try
        {
            bytes = Base64Url.DecodeFromChars(value);
        }
        catch (FormatException)
        {
            return false;
        }

        var parts = Encoding.ASCII.GetString(bytes).Split(':');
        if (parts.Length != 2
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks < 0 || ticks > DateTime.MaxValue.Ticks
            || !Guid.TryParseExact(parts[1], "N", out var lineId))
        {
            return false;
        }

        cursor = new StatementCursor(new DateTimeOffset(ticks, TimeSpan.Zero), lineId);
        return true;
    }
}
