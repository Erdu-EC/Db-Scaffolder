SELECT c.object_id, c.name, t.name, t.is_user_defined, SCHEMA_NAME(t.schema_id), c.max_length,
       c.precision, c.scale, c.is_nullable, c.collation_name,
       CONVERT(nvarchar(64), ic.seed_value), CONVERT(nvarchar(64), ic.increment_value),
       cc.definition, cc.is_persisted, c.is_rowguidcol, c.is_sparse, dc.name, dc.definition
FROM sys.columns c
JOIN sys.types t ON t.user_type_id = c.user_type_id
LEFT JOIN sys.identity_columns ic ON ic.object_id = c.object_id AND ic.column_id = c.column_id
LEFT JOIN sys.computed_columns cc ON cc.object_id = c.object_id AND cc.column_id = c.column_id
LEFT JOIN sys.default_constraints dc ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
WHERE c.object_id IN (SELECT value FROM OPENJSON(@ids) WITH (value int '$'))
ORDER BY c.object_id, c.column_id
