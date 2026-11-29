using System.Text.Json.Serialization;
using System.Text.Json;

namespace DbScaffolder.Configuration;

/// <summary>
/// Contenido de <c>schema.manifest.json</c>. Las rutas son relativas al manifiesto. Ver
/// <c>schema.manifest.schema.json</c>.
/// </summary>
/// <remarks>
/// Las propiedades opcionales usan <c>set</c> y no <c>init</c>: con el source generator de System.Text.Json una
/// propiedad <c>init</c> ausente del JSON queda en <c>null</c> en lugar de conservar su valor por defecto.
/// </remarks>
internal sealed record ScaffoldManifest
{
    [JsonPropertyName("$schema")]
    public string? Schema { get; set; }

    public required string DatabaseEngine { get; init; }

    /// <summary>
    /// Cadena de la base de referencia, o <c>Name=&lt;clave&gt;</c> para leer <c>ConnectionStrings:&lt;clave&gt;</c>
    /// de <see cref="AppSettings"/> (igual que <c>dotnet ef</c>). Admite variables de entorno con <c>%VAR%</c>.
    /// </summary>
    public required string ConnectionString { get; init; }

    /// <summary>
    /// Archivos appsettings para resolver <c>Name=</c>, en orden de prioridad creciente.
    /// </summary>
    public IReadOnlyList<string> AppSettings { get; set; } = [];

    /// <summary>
    /// Carpeta que contiene <c>schema/</c> (el DDL) y <c>seeds/</c> (los datos).
    /// </summary>
    public required string OutputDir { get; init; }

    /// <summary>
    /// Objetos que el proyecto usa directamente, por esquema (<c>{ "GL": ["Journal"] }</c>), además de las
    /// entidades de <see cref="ScaffoldConfig"/>. Son el punto de partida del cierre de dependencias.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> DatabaseObjects { get; set; }
        = new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>
    /// Objetos que ya existen en la base destino: no se generan ni se recorren sus dependencias.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> ExcludeDatabaseObjects { get; set; }
        = new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>
    /// Tablas cuyos datos se extraen a <c>seeds/</c> de <see cref="OutputDir"/>, por esquema (<c>{ "Core": ["Setup"] }</c>): catálogos que la
    /// aplicación necesita poblados. También se generan como objetos declarados.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> SeedData { get; set; }
        = new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>
    /// <c>scaffold.config.json</c> de EF Core: sus tablas y vistas se agregan a <see cref="DatabaseObjects"/> (van a <c>app/</c>).
    /// </summary>
    public string? ScaffoldConfig { get; set; }

    /// <summary>
    /// Si es <c>true</c>, también se generan las tablas a las que apuntan las claves foráneas (base más fiel y
    /// mucho más grande). Por defecto esas FKs se omiten.
    /// </summary>
    public bool FollowForeignKeys { get; set; }

    public bool IncludeTriggers { get; set; } = true;
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(ScaffoldManifest))]
internal sealed partial class ManifestJsonContext : JsonSerializerContext
{
}
