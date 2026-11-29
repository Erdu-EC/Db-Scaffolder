SELECT s.object_id, t.name, t.is_user_defined, SCHEMA_NAME(t.schema_id), s.precision, s.scale,
       CONVERT(nvarchar(64), s.start_value), CONVERT(nvarchar(64), s.increment),
       CONVERT(nvarchar(64), s.minimum_value), CONVERT(nvarchar(64), s.maximum_value),
       s.is_cycling, s.is_cached, s.cache_size
FROM sys.sequences s
JOIN sys.types t ON t.user_type_id = s.user_type_id
WHERE s.object_id IN (SELECT value FROM OPENJSON(@ids) WITH (value int '$'))
