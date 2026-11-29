SELECT m.object_id, m.definition, m.uses_ansi_nulls, m.uses_quoted_identifier,
       CONVERT(bit, ISNULL(tr.is_disabled, 0))
FROM sys.sql_modules m
LEFT JOIN sys.triggers tr ON tr.object_id = m.object_id
WHERE m.object_id IN (SELECT value FROM OPENJSON(@ids) WITH (value int '$'))
