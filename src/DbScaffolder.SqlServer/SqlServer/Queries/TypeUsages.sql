SELECT c.object_id, c.user_type_id
FROM sys.columns c
JOIN sys.types t ON t.user_type_id = c.user_type_id
WHERE t.is_user_defined = 1
UNION
SELECT p.object_id, p.user_type_id
FROM sys.parameters p
JOIN sys.types t ON t.user_type_id = p.user_type_id
WHERE t.is_user_defined = 1
