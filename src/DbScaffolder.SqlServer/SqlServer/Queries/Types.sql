SELECT t.user_type_id, SCHEMA_NAME(t.schema_id), t.name, t.is_table_type, t.is_assembly_type,
       tt.type_table_object_id
FROM sys.types t
LEFT JOIN sys.table_types tt ON tt.user_type_id = t.user_type_id
WHERE t.is_user_defined = 1
