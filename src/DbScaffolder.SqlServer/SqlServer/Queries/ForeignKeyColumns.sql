SELECT fk.parent_object_id, fk.name, fk.referenced_object_id, fk.delete_referential_action,
       fk.update_referential_action, fk.is_not_for_replication, fk.is_disabled, fk.is_not_trusted,
       pc.name, rc.name
FROM sys.foreign_keys fk
JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
JOIN sys.columns pc ON pc.object_id = fkc.parent_object_id AND pc.column_id = fkc.parent_column_id
JOIN sys.columns rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
WHERE fk.parent_object_id IN (SELECT value FROM OPENJSON(@ids) WITH (value int '$'))
ORDER BY fk.parent_object_id, fk.name, fkc.constraint_column_id
