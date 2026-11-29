SELECT cc.parent_object_id, cc.name, cc.definition, cc.is_disabled
FROM sys.check_constraints cc
WHERE cc.parent_object_id IN (SELECT value FROM OPENJSON(@ids) WITH (value int '$'))
