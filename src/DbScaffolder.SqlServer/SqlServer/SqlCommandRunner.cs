using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;

namespace DbScaffolder.SqlServer;

/// <summary>
/// Ejecuta una consulta de solo lectura y mapea cada fila: timeout de 300 s y cancelación en todas.
/// </summary>
internal static class SqlCommandRunner
{
    public const int CommandTimeoutSeconds = 300;

    public static async Task<List<T>> ReadAsync<T>(
        SqlConnection connection,
        string sql,
        Func<SqlDataReader, T> map,
        CancellationToken cancellationToken,
        params SqlParameter[] parameters)
    {
        await using var command = new SqlCommand(sql, connection);
        command.CommandTimeout = CommandTimeoutSeconds;
        command.Parameters.AddRange(parameters);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<T>();

        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    /// <summary>
    /// Parámetro <c>@ids</c> con los ids como arreglo JSON (<c>[1,2,3]</c>) para
    /// <c>OPENJSON(@ids) WITH (value int '$')</c>: una sola sentencia sin importar cuántos ids haya (no choca con el
    /// tope de 2100 parámetros). Requiere nivel de compatibilidad 130 o superior.
    /// </summary>
    public static SqlParameter IdsParameter(IEnumerable<int> ids)
    {
        var json = "[" + string.Join(",", ids.Order().Select(id => id.ToString(CultureInfo.InvariantCulture))) + "]";
        return new SqlParameter("@ids", SqlDbType.NVarChar, -1) { Value = json };
    }
}

internal static class SqlDataReaderExtensions
{
    public static string? GetNullableString(this SqlDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    public static bool GetBooleanOrFalse(this SqlDataReader reader, int ordinal)
    {
        return !reader.IsDBNull(ordinal) && reader.GetBoolean(ordinal);
    }

    public static int? GetNullableInt32(this SqlDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);
    }
}
