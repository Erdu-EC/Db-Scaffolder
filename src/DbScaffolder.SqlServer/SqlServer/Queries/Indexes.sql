SELECT i.object_id, i.index_id, i.name, i.type, i.is_unique, i.is_primary_key, i.is_unique_constraint,
       i.ignore_dup_key, i.filter_definition
FROM sys.indexes i
WHERE i.object_id IN (SELECT value FROM OPENJSON(@ids) WITH (value int '$')) AND i.type > 0 AND i.is_hypothetical = 0
