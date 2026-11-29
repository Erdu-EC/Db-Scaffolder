SELECT DISTINCT d.referencing_id, d.referenced_class, d.referenced_id, d.referenced_schema_name,
       d.referenced_entity_name, d.referenced_database_name, d.referenced_server_name
FROM sys.sql_expression_dependencies d
WHERE d.referencing_class = 1
  AND d.referenced_class IN (1, 6)
  AND d.referenced_entity_name IS NOT NULL
