using DbScaffolder.Model;

namespace DbScaffolder.Tests.Infrastructure;

internal sealed class TestCatalog
{
    public const string DatabaseName = "TestDb";
    public const string Collation = "SQL_Latin1_General_CP1_CI_AS";

    private readonly List<ObjectRow> _objects = [];
    private readonly List<TypeRow> _types = [];
    private readonly List<DependencyRow> _dependencies = [];
    private readonly List<TypeUsageRow> _typeUsages = [];
    private readonly List<ForeignKeyRow> _foreignKeys = [];
    private int _nextId = 100;

    public int Table(string name)
    {
        return AddObject(name, "U");
    }

    public int View(string name)
    {
        return AddObject(name, "V");
    }

    public int Procedure(string name)
    {
        return AddObject(name, "P");
    }

    public int ScalarFunction(string name)
    {
        return AddObject(name, "FN");
    }

    public int Trigger(string name, int parentObjectId)
    {
        return AddObject(name, "TR", parentObjectId);
    }

    public int Synonym(string name)
    {
        return AddObject(name, "SN");
    }

    /// <summary>
    /// Default o check de <paramref name="tableId"/> (sus dependencias se atribuyen a la tabla).
    /// </summary>
    public int Constraint(string name, int tableId)
    {
        return AddObject($"dbo.{name}", "D", tableId);
    }

    public int TableType(string name)
    {
        var id = _nextId++;
        var objectName = ObjectName.Parse(name);
        _types.Add(new TypeRow(id, objectName.Schema, objectName.Name, true, false, id + 10_000));
        return id;
    }

    public int AliasType(string name)
    {
        var id = _nextId++;
        var objectName = ObjectName.Parse(name);
        _types.Add(new TypeRow(id, objectName.Schema, objectName.Name, false, false, null));
        return id;
    }

    public TestCatalog References(int fromObjectId, int toObjectId)
    {
        _dependencies.Add(new DependencyRow(fromObjectId, DbObjectClass.Object, toObjectId, null, "unused", null, null));
        return this;
    }

    public TestCatalog ReferencesByName(int fromObjectId, string? schema, string name)
    {
        _dependencies.Add(new DependencyRow(fromObjectId, DbObjectClass.Object, null, schema, name, null, null));
        return this;
    }

    public TestCatalog ReferencesExternal(int fromObjectId, string database, string schema, string name)
    {
        _dependencies.Add(new DependencyRow(fromObjectId, DbObjectClass.Object, null, schema, name, database, null));
        return this;
    }

    public TestCatalog UsesType(int objectId, int userTypeId)
    {
        _typeUsages.Add(new TypeUsageRow(objectId, userTypeId));
        return this;
    }

    public TestCatalog ForeignKey(string name, int parentId, int referencedId)
    {
        _foreignKeys.Add(new ForeignKeyRow(name, parentId, referencedId));
        return this;
    }

    public DatabaseCatalog Build()
    {
        return DatabaseCatalog.Create(DatabaseName, Collation, _objects, _types, _dependencies, _typeUsages, _foreignKeys);
    }

    private int AddObject(string name, string typeCode, int parent = 0)
    {
        var id = _nextId++;
        var objectName = ObjectName.Parse(name);
        _objects.Add(new ObjectRow(id, objectName.Schema, objectName.Name, typeCode, parent));
        return id;
    }
}
