namespace DbScaffolder.Model;

internal sealed record ForeignKeyEdge(string Name, DbObjectId Parent, DbObjectId Referenced);

/// <summary>
/// Vista ligera de toda la base de referencia: qué objetos existen y cómo se referencian entre sí. No incluye
/// definiciones (columnas, índices, código); esas se leen después, solo para los objetos seleccionados.
/// </summary>
internal sealed class DatabaseCatalog
{
    private static readonly IReadOnlyList<DbObjectId> NoIds = [];
    private static readonly IReadOnlyList<ForeignKeyEdge> NoForeignKeys = [];
    private static readonly IReadOnlyList<string> NoNames = [];

    private readonly Dictionary<DbObjectId, DbObject> _objects = [];
    private readonly Dictionary<ObjectName, DbObject> _objectsByName = new(ObjectName.Comparer);
    private readonly Dictionary<ObjectName, DbObject> _typesByName = new(ObjectName.Comparer);
    private readonly Dictionary<DbObjectId, List<DbObjectId>> _references = [];
    private readonly Dictionary<DbObjectId, List<DbObjectId>> _triggers = [];
    private readonly Dictionary<DbObjectId, List<ForeignKeyEdge>> _foreignKeys = [];
    private readonly Dictionary<DbObjectId, List<string>> _externalReferences = [];
    private readonly Dictionary<DbObjectId, List<string>> _unresolvedReferences = [];

    private DatabaseCatalog(string databaseName, string defaultCollation, string defaultSchema)
    {
        DatabaseName = databaseName;
        DefaultCollation = defaultCollation;
        DefaultSchema = defaultSchema;
    }

    public string DatabaseName { get; }

    public string DefaultCollation { get; }
    private string DefaultSchema { get; }

    public static DatabaseCatalog Create(
        string databaseName,
        string defaultCollation,
        IEnumerable<ObjectRow> objects,
        IEnumerable<TypeRow> types,
        IEnumerable<DependencyRow> dependencies,
        IEnumerable<TypeUsageRow> typeUsages,
        IEnumerable<ForeignKeyRow> foreignKeys,
        string defaultSchema = "dbo")
    {
        var catalog = new DatabaseCatalog(databaseName, defaultCollation, defaultSchema);

        // Los defaults y checks aparecen en sys.sql_expression_dependencies como objetos propios; sus dependencias
        // se atribuyen a la tabla dueña. Igual con el objeto interno que guarda las columnas de un tipo tabla.
        var owners = new Dictionary<int, DbObjectId>();

        foreach (var row in objects)
        {
            if (row.TypeCode is "C" or "D")
            {
                owners[row.ObjectId] = DbObjectId.Object(row.ParentObjectId);
                continue;
            }

            var kind = ToKind(row.TypeCode);
            int? parent = row.ParentObjectId == 0 ? null : row.ParentObjectId;
            catalog.Add(new DbObject(
                DbObjectId.Object(row.ObjectId),
                new ObjectName(row.Schema, row.Name),
                kind,
                row.TypeCode,
                parent));
        }

        foreach (var row in types)
        {
            var kind = row.IsAssemblyType
                ? DbObjectKind.Unsupported
                : row.IsTableType
                    ? DbObjectKind.TableType
                    : DbObjectKind.AliasType;
            var type = new DbObject(
                DbObjectId.Type(row.UserTypeId),
                new ObjectName(row.Schema, row.Name),
                kind,
                "TYPE",
                TypeTableObjectId: row.TypeTableObjectId);
            catalog.Add(type);

            if (row.TypeTableObjectId is { } typeTableObjectId)
            {
                owners[typeTableObjectId] = type.Id;
            }
        }

        foreach (var row in dependencies)
        {
            if (catalog.ResolveOwner(row.ReferencingId, owners) is not { } source)
            {
                continue;
            }

            catalog.AddDependency(source, row);
        }

        foreach (var row in typeUsages)
        {
            if (catalog.ResolveOwner(row.ObjectId, owners) is not { } source)
            {
                continue;
            }

            var target = DbObjectId.Type(row.UserTypeId);

            if (catalog._objects.ContainsKey(target))
            {
                catalog.AddReference(source, target);
            }
        }

        foreach (var row in foreignKeys)
        {
            var edge = new ForeignKeyEdge(
                row.Name,
                DbObjectId.Object(row.ParentObjectId),
                DbObjectId.Object(row.ReferencedObjectId));

            if (!catalog._objects.ContainsKey(edge.Parent) || !catalog._objects.ContainsKey(edge.Referenced))
            {
                continue;
            }

            GetOrAdd(catalog._foreignKeys, edge.Parent).Add(edge);
        }

        catalog.SortForDeterminism();
        return catalog;
    }

    public DbObject Get(DbObjectId id)
    {
        return _objects[id];
    }

    public bool TryGet(DbObjectId id, out DbObject obj)
    {
        return _objects.TryGetValue(id, out obj!);
    }

    /// <summary>
    /// Busca primero entre los objetos y después entre los tipos (pueden compartir nombre).
    /// </summary>
    public bool TryFind(ObjectName name, out DbObject obj)
    {
        return _objectsByName.TryGetValue(name, out obj!) || _typesByName.TryGetValue(name, out obj!);
    }

    public IReadOnlyList<DbObject> FindScaffoldableObjectsInSchemas(
        IReadOnlySet<string> schemas,
        bool includeAll = false)
    {
        return
        [
            .. _objects.Values
                .Where(obj => (obj.Kind is DbObjectKind.Table or DbObjectKind.View)
                              && (includeAll || schemas.Contains(obj.Name.Schema)))
                .OrderBy(obj => obj.Name, Comparer<ObjectName>.Create(CompareNames))
        ];
    }

    /// <summary>
    /// Objetos y tipos que <paramref name="id"/> necesita (código, constraints, columnas calculadas, tipos de
    /// columnas y parámetros).
    /// </summary>
    public IReadOnlyList<DbObjectId> GetReferences(DbObjectId id)
    {
        return _references.TryGetValue(id, out var list) ? list : NoIds;
    }

    public IReadOnlyList<DbObjectId> GetTriggers(DbObjectId id)
    {
        return _triggers.TryGetValue(id, out var list) ? list : NoIds;
    }

    /// <summary>
    /// Claves foráneas declaradas en la tabla <paramref name="id"/>.
    /// </summary>
    public IReadOnlyList<ForeignKeyEdge> GetForeignKeys(DbObjectId id)
    {
        return _foreignKeys.TryGetValue(id, out var list) ? list : NoForeignKeys;
    }

    /// <summary>
    /// Referencias a objetos de otra base de datos o servidor (no se generan).
    /// </summary>
    public IReadOnlyList<string> GetExternalReferences(DbObjectId id)
    {
        return _externalReferences.TryGetValue(id, out var list) ? list : NoNames;
    }

    /// <summary>
    /// Nombres que el código menciona y no existen en la base (tablas temporales, alias, objetos borrados).
    /// </summary>
    public IReadOnlyList<string> GetUnresolvedReferences(DbObjectId id)
    {
        return _unresolvedReferences.TryGetValue(id, out var list) ? list : NoNames;
    }

    private static DbObjectKind ToKind(string typeCode)
    {
        return typeCode switch
        {
            "U" => DbObjectKind.Table,
            "V" => DbObjectKind.View,
            "P" => DbObjectKind.Procedure,
            "FN" => DbObjectKind.ScalarFunction,
            "IF" => DbObjectKind.InlineTableFunction,
            "TF" => DbObjectKind.TableFunction,
            "TR" => DbObjectKind.Trigger,
            "SO" => DbObjectKind.Sequence,
            _ => DbObjectKind.Unsupported
        };
    }

    private static List<T> GetOrAdd<T>(Dictionary<DbObjectId, List<T>> map, DbObjectId key)
    {
        if (!map.TryGetValue(key, out var list))
        {
            list = [];
            map[key] = list;
        }

        return list;
    }

    private void Add(DbObject obj)
    {
        _objects[obj.Id] = obj;

        var byName = obj.Id.Class == DbObjectClass.Type ? _typesByName : _objectsByName;
        byName[obj.Name] = obj;

        if (obj is { Kind: DbObjectKind.Trigger, ParentObjectId: { } parent })
        {
            GetOrAdd(_triggers, DbObjectId.Object(parent)).Add(obj.Id);
        }
    }

    private DbObjectId? ResolveOwner(int objectId, Dictionary<int, DbObjectId> owners)
    {
        if (owners.TryGetValue(objectId, out var owner))
        {
            return _objects.ContainsKey(owner) ? owner : null;
        }

        var id = DbObjectId.Object(objectId);
        if (_objects.ContainsKey(id))
        {
            return id;
        }

        var typeId = DbObjectId.Type(objectId);
        return _objects.ContainsKey(typeId) ? typeId : null;
    }

    private void AddDependency(DbObjectId source, DependencyRow row)
    {
        if (row.ReferencedId is { } referencedId)
        {
            var target = row.ReferencedClass == DbObjectClass.Type
                ? DbObjectId.Type(referencedId)
                : DbObjectId.Object(referencedId);

            if (_objects.ContainsKey(target))
            {
                AddReference(source, target);
            }

            return;
        }

        var isExternal = row.ReferencedServer is not null
            || (row.ReferencedDatabase is not null
                && !string.Equals(row.ReferencedDatabase, DatabaseName, StringComparison.OrdinalIgnoreCase));

        if (isExternal)
        {
            var parts = new[] { row.ReferencedServer, row.ReferencedDatabase, row.ReferencedSchema, row.ReferencedName };
            AddName(_externalReferences, source, string.Join('.', parts.Where(part => part is not null)));
            return;
        }

        var byName = row.ReferencedClass == DbObjectClass.Type ? _typesByName : _objectsByName;
        // Sin esquema explícito, resolver en el esquema del objeto y después en el esquema por defecto del motor.
        string[] candidates = row.ReferencedSchema is not null
            ? [row.ReferencedSchema]
            : [_objects[source].Name.Schema, DefaultSchema];

        foreach (var schema in candidates)
        {
            if (byName.TryGetValue(new ObjectName(schema, row.ReferencedName), out var found))
            {
                AddReference(source, found.Id);
                return;
            }
        }

        // Pseudotablas de los triggers: no son objetos de la base.
        if (row.ReferencedSchema is null
            && _objects[source].Kind == DbObjectKind.Trigger
            && (string.Equals(row.ReferencedName, "inserted", StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.ReferencedName, "deleted", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var unresolved = row.ReferencedSchema is null
            ? row.ReferencedName
            : $"{row.ReferencedSchema}.{row.ReferencedName}";
        AddName(_unresolvedReferences, source, unresolved);
    }

    private void AddReference(DbObjectId source, DbObjectId target)
    {
        if (source == target)
        {
            return;
        }

        var list = GetOrAdd(_references, source);

        if (!list.Contains(target))
        {
            list.Add(target);
        }
    }

    private static void AddName(Dictionary<DbObjectId, List<string>> map, DbObjectId source, string name)
    {
        var list = GetOrAdd(map, source);

        if (!list.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            list.Add(name);
        }
    }

    private void SortForDeterminism()
    {
        Comparison<DbObjectId> byName = (left, right) => CompareNames(_objects[left].Name, _objects[right].Name);

        foreach (var list in _references.Values)
        {
            list.Sort(byName);
        }

        foreach (var list in _triggers.Values)
        {
            list.Sort(byName);
        }

        foreach (var list in _foreignKeys.Values)
        {
            list.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name));
        }

        foreach (var list in _externalReferences.Values.Concat(_unresolvedReferences.Values))
        {
            list.Sort(StringComparer.OrdinalIgnoreCase);
        }
    }

    public static int CompareNames(ObjectName left, ObjectName right)
    {
        var bySchema = StringComparer.OrdinalIgnoreCase.Compare(left.Schema, right.Schema);
        return bySchema != 0 ? bySchema : StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name);
    }
}
