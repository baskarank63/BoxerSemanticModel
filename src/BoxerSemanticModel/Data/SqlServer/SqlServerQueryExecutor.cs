using BoxerSemanticModel.Models;
using BoxerSemanticModel.Query;
using Microsoft.Data.SqlClient;

namespace BoxerSemanticModel.Data.SqlServer;

/// <summary>Executes against SQL Server via Microsoft.Data.SqlClient.</summary>
public sealed class SqlServerQueryExecutor(string connectionString) : IQueryExecutor
{
    public string ConnectionType => "SqlServer";

    public async Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            // database_id <= 4 are the fixed system databases (master, tempdb, model, msdb).
            const string sql = "SELECT name FROM sys.databases WHERE database_id > 4 ORDER BY name";
            await using var cmd = new SqlCommand(sql, connection);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

            var names = new List<string>();
            while (await reader.ReadAsync(cancellationToken))
            {
                names.Add(reader.GetString(0));
            }

            return names;
        }
        catch (SqlException ex)
        {
            throw new DatabaseUnavailableException(ex);
        }
    }

    public async Task<ModelSchema> GetSchemaAsync(string modelName, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            var tables = new List<TableInfo>();

            // Read every table name into memory and let the reader/command close (this
            // block exits) BEFORE issuing any per-table column query — the same reader-
            // reuse pitfall bit the PostgreSQL/MySQL executors, so it's handled up front here.
            var tableNames = new List<string>();
            const string tablesSql = "SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE'";
            await using (var tablesCmd = new SqlCommand(tablesSql, connection))
            await using (var reader = await tablesCmd.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    tableNames.Add(reader.GetString(0));
                }
            }

            foreach (var tableName in tableNames)
            {
                tables.Add(new TableInfo(tableName, await GetColumnsAsync(connection, tableName, cancellationToken)));
            }

            var relationships = await GetRelationshipsAsync(connection, cancellationToken);

            return new ModelSchema(modelName, tables, relationships);
        }
        catch (SqlException ex)
        {
            throw new DatabaseUnavailableException(modelName, ex);
        }
    }

    /// <summary>
    /// Discovers FK relationships via the ANSI-standard INFORMATION_SCHEMA views (also used, in
    /// dialect-appropriate form, by PostgreSQL and MySQL) so the query compiler can auto-JOIN
    /// tables referenced together in a query.
    /// </summary>
    private static async Task<IReadOnlyList<RelationshipInfo>> GetRelationshipsAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        const string relationshipsSql = """
            SELECT kcu.TABLE_NAME, kcu.COLUMN_NAME, kcu2.TABLE_NAME, kcu2.COLUMN_NAME
            FROM INFORMATION_SCHEMA.REFERENTIAL_CONSTRAINTS rc
            JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE kcu
                ON rc.CONSTRAINT_NAME = kcu.CONSTRAINT_NAME AND rc.CONSTRAINT_SCHEMA = kcu.CONSTRAINT_SCHEMA
            JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE kcu2
                ON rc.UNIQUE_CONSTRAINT_NAME = kcu2.CONSTRAINT_NAME AND rc.UNIQUE_CONSTRAINT_SCHEMA = kcu2.CONSTRAINT_SCHEMA
                AND kcu.ORDINAL_POSITION = kcu2.ORDINAL_POSITION
            """;
        await using var cmd = new SqlCommand(relationshipsSql, connection);

        var relationships = new List<RelationshipInfo>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            relationships.Add(new RelationshipInfo(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
        }

        return relationships;
    }

    private static async Task<IReadOnlyList<ColumnInfo>> GetColumnsAsync(SqlConnection connection, string table, CancellationToken cancellationToken)
    {
        const string columnsSql = """
            SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE, NUMERIC_PRECISION, NUMERIC_SCALE
            FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_NAME = @table
            """;
        await using var cmd = new SqlCommand(columnsSql, connection);
        cmd.Parameters.AddWithValue("@table", table);

        var columns = new List<ColumnInfo>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var name = reader.GetString(0);
            var sqlType = reader.GetString(1);
            var isNullable = reader.GetString(2).Equals("YES", StringComparison.OrdinalIgnoreCase);
            int? precision = reader.IsDBNull(3) ? null : Convert.ToInt32(reader.GetValue(3));
            int? scale = reader.IsDBNull(4) ? null : Convert.ToInt32(reader.GetValue(4));
            columns.Add(new ColumnInfo(name, MapDataType(sqlType), isNullable, precision, scale));
        }

        return columns;
    }

    private static ColumnDataType MapDataType(string sqlType) => sqlType.ToLowerInvariant() switch
    {
        "varchar" or "nvarchar" or "char" or "nchar" or "text" or "ntext" => ColumnDataType.String,
        "tinyint" or "smallint" or "int" or "bigint" => ColumnDataType.Integer,
        "decimal" or "numeric" or "float" or "real" or "money" or "smallmoney" => ColumnDataType.Decimal,
        "date" or "datetime" or "datetime2" or "smalldatetime" or "time" or "datetimeoffset" => ColumnDataType.Date,
        "bit" => ColumnDataType.Boolean,
        _ => ColumnDataType.Other,
    };

    public async Task<QueryExecutionResult> ExecuteQueryAsync(CompiledQuery query, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            await using var cmd = new SqlCommand(query.Sql, connection)
            {
                CommandTimeout = (int)timeout.TotalSeconds,
            };

            foreach (var (name, value) in query.Parameters)
            {
                cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
            }

            var rows = new List<IReadOnlyDictionary<string, object?>>();
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var row = new Dictionary<string, object?>();
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    row[query.ResultColumns[i]] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                }

                rows.Add(row);
            }

            return new QueryExecutionResult(query.ResultColumns, rows);
        }
        catch (SqlException ex) when (ex.Number is -2) // -2 = timeout expired
        {
            throw new QueryTimeoutException(query.Sql);
        }
        catch (SqlException ex)
        {
            throw new QueryExecutionFailedException(ex, query.Sql);
        }
    }
}
