SELECT t.object_id, t.temporal_type, t.is_memory_optimized
FROM sys.tables t
WHERE t.object_id IN (SELECT value FROM OPENJSON(@ids) WITH (value int '$'))
