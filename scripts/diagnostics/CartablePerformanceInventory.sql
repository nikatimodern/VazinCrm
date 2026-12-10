-- Stage 10.4: read-only diagnostics. Run in the selected CRM database in SSMS.
-- Does not create indexes, enable Query Store, modify data, or reset statistics.
-- Review output with representative workload/actual execution plans before DDL.
SET NOCOUNT ON;
SELECT DB_NAME() AS DatabaseName, SYSDATETIME() AS CapturedAt;
SELECT SCHEMA_NAME(t.schema_id) AS SchemaName, t.name AS TableName,
       i.name AS IndexName, i.type_desc, i.is_unique, i.has_filter, i.filter_definition,
       ic.key_ordinal, ic.is_included_column, ic.is_descending_key, c.name AS ColumnName
FROM sys.tables AS t
JOIN sys.indexes AS i ON i.object_id = t.object_id
JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE t.name IN ('PreFactors','Accountancies','RequestAmounts','Transfers','Deals','Factors',
                 'Attachments','ExternalMappings','OrderHeads','RequestAmountOrderHeads',
                 'RequestAmountSupplyFactors','RequestAmountPayments','SupplyFactors')
ORDER BY SchemaName, TableName, i.index_id, ic.is_included_column, ic.key_ordinal, ic.index_column_id;

-- Query Store state only; no enabling or changes.
SELECT actual_state_desc, desired_state_desc, readonly_reason, current_storage_size_mb,
       max_storage_size_mb FROM sys.database_query_store_options;

-- Missing-index DMV suggestions are transient, workload-dependent and NOT DDL.
-- On SQL Server, this section needs the appropriate server performance-state permission.
BEGIN TRY
    SELECT TOP (30) OBJECT_SCHEMA_NAME(d.object_id, d.database_id) AS SchemaName,
           OBJECT_NAME(d.object_id, d.database_id) AS TableName,
           d.equality_columns, d.inequality_columns, d.included_columns,
           gs.user_seeks, gs.user_scans, gs.avg_total_user_cost, gs.avg_user_impact,
           gs.last_user_seek
    FROM sys.dm_db_missing_index_details AS d
    JOIN sys.dm_db_missing_index_groups AS g ON g.index_handle = d.index_handle
    JOIN sys.dm_db_missing_index_group_stats AS gs ON gs.group_handle = g.index_group_handle
    WHERE d.database_id = DB_ID()
      AND OBJECT_NAME(d.object_id, d.database_id) IN ('PreFactors','Accountancies','RequestAmounts',
          'Transfers','Deals','Factors','Attachments','ExternalMappings','OrderHeads',
          'RequestAmountOrderHeads','RequestAmountSupplyFactors','RequestAmountPayments','SupplyFactors')
    ORDER BY (gs.user_seeks + gs.user_scans) * gs.avg_total_user_cost * gs.avg_user_impact DESC;
END TRY
BEGIN CATCH
    SELECT ERROR_MESSAGE() AS DiagnosticsUnavailable;
END CATCH;
