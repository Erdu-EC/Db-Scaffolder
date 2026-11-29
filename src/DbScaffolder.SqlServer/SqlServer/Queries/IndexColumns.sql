SELECT ic.object_id, ic.index_id, ic.key_ordinal, ic.is_descending_key, ic.is_included_column, c.name
FROM sys.index_columns ic
JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE ic.object_id IN (SELECT value FROM OPENJSON(@ids) WITH (value int '$'))
ORDER BY ic.object_id, ic.index_id, ic.key_ordinal, ic.index_column_id
