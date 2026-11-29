namespace DbScaffolder.Model;

/// <summary>
/// Los objetos (<c>sys.objects.object_id</c>) y los tipos de usuario (<c>sys.types.user_type_id</c>) tienen espacios de
/// identificadores distintos, así que el id siempre va acompañado de su clase.
/// </summary>
internal enum DbObjectClass
{
    Object,
    Type
}

internal readonly record struct DbObjectId(DbObjectClass Class, int Value)
{
    public static DbObjectId Object(int objectId)
    {
        return new DbObjectId(DbObjectClass.Object, objectId);
    }

    public static DbObjectId Type(int userTypeId)
    {
        return new DbObjectId(DbObjectClass.Type, userTypeId);
    }
}

internal enum DbObjectKind
{
    Table,
    View,
    Procedure,
    ScalarFunction,
    InlineTableFunction,
    TableFunction,
    Trigger,
    Sequence,
    AliasType,
    TableType,
    Unsupported
}

/// <param name="TypeCode">Código de <c>sys.objects.type</c>, o <c>TYPE</c> para tipos de usuario.</param>
/// <param name="ParentObjectId">Tabla o vista de un trigger.</param>
/// <param name="TypeTableObjectId">Objeto interno que guarda columnas e índices de un tipo tabla.</param>
internal sealed record DbObject(
    DbObjectId Id,
    ObjectName Name,
    DbObjectKind Kind,
    string TypeCode,
    int? ParentObjectId = null,
    int? TypeTableObjectId = null
)
{
    public bool IsModule
    {
        get
        {
            return Kind is DbObjectKind.View
                or DbObjectKind.Procedure
                or DbObjectKind.ScalarFunction
                or DbObjectKind.InlineTableFunction
                or DbObjectKind.TableFunction
                or DbObjectKind.Trigger;
        }
    }

    public override string ToString()
    {
        return $"{Name} ({Kind.Describe()})";
    }
}

internal static class DbObjectKindExtensions
{
    public static string Describe(this DbObjectKind kind)
    {
        return kind switch
        {
            DbObjectKind.Table => "table",
            DbObjectKind.View => "view",
            DbObjectKind.Procedure => "procedure",
            DbObjectKind.ScalarFunction => "scalar function",
            DbObjectKind.InlineTableFunction => "inline table function",
            DbObjectKind.TableFunction => "table function",
            DbObjectKind.Trigger => "trigger",
            DbObjectKind.Sequence => "sequence",
            DbObjectKind.AliasType => "alias type",
            DbObjectKind.TableType => "table type",
            _ => "unsupported object"
        };
    }

    public static string Category(this DbObjectKind kind)
    {
        return kind switch
        {
            DbObjectKind.Table => "tables",
            DbObjectKind.View => "views",
            DbObjectKind.Procedure => "procedures",
            DbObjectKind.ScalarFunction or DbObjectKind.InlineTableFunction or DbObjectKind.TableFunction => "functions",
            DbObjectKind.Trigger => "triggers",
            DbObjectKind.Sequence => "sequences",
            DbObjectKind.AliasType or DbObjectKind.TableType => "types",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The object kind cannot be scripted.")
        };
    }

    /// <summary>
    /// Prioridad al ordenar los scripts: entre objetos sin dependencias pendientes se crea primero el de menor rango.
    /// </summary>
    public static int Rank(this DbObjectKind kind)
    {
        return kind switch
        {
            DbObjectKind.AliasType => 1,
            DbObjectKind.TableType => 2,
            DbObjectKind.Sequence => 3,
            DbObjectKind.ScalarFunction or DbObjectKind.InlineTableFunction or DbObjectKind.TableFunction => 4,
            DbObjectKind.Table => 5,
            DbObjectKind.View => 6,
            DbObjectKind.Procedure => 7,
            DbObjectKind.Trigger => 8,
            _ => 9
        };
    }
}
