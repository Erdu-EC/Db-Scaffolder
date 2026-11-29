SELECT t.user_type_id, bt.name, t.max_length, t.precision, t.scale, t.is_nullable
FROM sys.types t
JOIN sys.types bt ON bt.user_type_id = t.system_type_id
WHERE t.user_type_id IN (SELECT value FROM OPENJSON(@ids) WITH (value int '$'))
