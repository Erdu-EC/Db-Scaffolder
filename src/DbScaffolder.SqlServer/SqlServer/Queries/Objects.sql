-- C y D (checks y defaults) solo sirven para atribuir sus dependencias a la tabla dueña.
SELECT o.object_id, SCHEMA_NAME(o.schema_id), o.name, RTRIM(o.type), o.parent_object_id
FROM sys.objects o
WHERE o.is_ms_shipped = 0
  AND o.type IN ('U', 'V', 'P', 'FN', 'IF', 'TF', 'TR', 'SO', 'SN', 'FS', 'FT', 'PC', 'TA', 'X', 'C', 'D')
