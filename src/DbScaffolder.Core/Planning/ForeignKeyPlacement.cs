using DbScaffolder.Model;

namespace DbScaffolder.Planning;

internal static class ForeignKeyPlacement
{
    /// <summary>
    /// Script donde va la clave foránea: el de la tabla que se crea después, así ambas tablas ya existen (esto
    /// resuelve también las referencias circulares). Si la tabla referenciada está excluida ya existe en el destino y
    /// la FK va con su tabla. Si no está ni seleccionada ni excluida, la FK se omite (devuelve <c>null</c>).
    /// </summary>
    public static DbObjectId? Host(
        DbObjectId parent,
        DbObjectId referenced,
        Selection selection,
        IReadOnlyDictionary<DbObjectId, int> creationOrder)
    {
        if (parent == referenced)
        {
            return parent;
        }

        if (selection.IsSelected(referenced))
        {
            return creationOrder[parent] > creationOrder[referenced] ? parent : referenced;
        }

        return selection.IsExcluded(referenced) ? parent : null;
    }
}
