using BoxerSemanticModel.Models;
using BoxerSemanticModel.Query;
using MySqlConnector;

namespace BoxerSemanticModel.Data.MySql;

/// <summary>
/// Executes against MySQL-wire-protocol-compatible engines via MySqlConnector. Used for
/// both genuine MySQL and StarRocks (StarRocks speaks the MySQL protocol and its
/// information_schema is MySQL-compatible), selected by the model's configured provider.
/// </summary>
public sealed class MySqlQueryExecutor(string connectionString, string connectionType) : IQueryExecutor
{
    public string ConnectionType => connectionType;

    private static readonly HashSet<string> SystemSchemas = new(StringComparer.OrdinalIgnoreCase)
    {
        "information_schema", "mysql", "performance_schema", "sys",
    };

    public async Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            await using var cmd = new MySqlCommand("SHOW DATABASES", connection);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

            var names = new List<string>();
            while (await reader.ReadAsync(cancellationToken))
            {
                var name = reader.GetString(0);
                if (!SystemSchemas.Contains(name))
                {
                    names.Add(name);
                }
            }

            names.Sort(StringComparer.Ordinal);
            return names;
        }
        catch (MySqlException ex)
        {
            throw new DatabaseUnavailableException(ex);
        }
    }

    public async Task<ModelSchema> GetSchemaAsync(string modelName, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            var databaseName = connection.Database;
            var tables = new List<TableInfo>();

            // Read every table name into memory and let the reader/command close (this
            // block exits) BEFORE issuing any per-table column query — a new command
            // can't run on this connection while a previous reader is still open.
            var tableNames = new List<string>();
            const string tablesSql = "SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = @db";
            await using (var tablesCmd = new MySqlCommand(tablesSql, connection))
            {
                tablesCmd.Parameters.AddWithValue("@db", databaseName);
                await using var reader = await tablesCmd.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    tableNames.Add(reader.GetString(0));
                }
            }

            foreach (var tableName in tableNames)
            {
                tables.Add(new TableInfo(tableName, await GetColumnsAsync(connection, databaseName, tableName, cancellationToken)));
            }

            var relationships = await GetRelationshipsAsync(connection, databaseName, cancellationToken);

            return new ModelSchema(modelName, tables, relationships);
        }
        catch (MySqlException ex)
        {
            throw new DatabaseUnavailableException(modelName, ex);
        }
    }

    /// <summary>
    /// Discovers FK relationships via the ANSI-standard INFORMATION_SCHEMA views (also used, in
    /// dialect-appropriate form, by SQL Server and PostgreSQL) so the query compiler can auto-JOIN
    /// tables referenced together in a query.
    /// </summary>
    private static async Task<IReadOnlyList<RelationshipInfo>> GetRelationshipsAsync(MySqlConnection connection, string database, CancellationToken cancellationToken)
    {
        const string relationshipsSql = """
            SELECT kcu.TABLE_NAME, kcu.COLUMN_NAME, kcu2.TABLE_NAME, kcu2.COLUMN_NAME
            FROM INFORMATION_SCHEMA.REFERENTIAL_CONSTRAINTS rc
            JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE kcu
                ON rc.CONSTRAINT_NAME = kcu.CONSTRAINT_NAME AND rc.CONSTRAINT_SCHEMA = kcu.CONSTRAINT_SCHEMA
            JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE kcu2
                ON rc.UNIQUE_CONSTRAINT_NAME = kcu2.CONSTRAINT_NAME AND rc.UNIQUE_CONSTRAINT_SCHEMA = kcu2.CONSTRAINT_SCHEMA
                AND kcu.ORDINAL_POSITION = kcu2.ORDINAL_POSITION
            WHERE rc.CONSTRAINT_SCHEMA = @db
            """;
        await using var cmd = new MySqlCommand(relationshipsSql, connection);
        cmd.Parameters.AddWithValue("@db", database);

        var relationships = new List<RelationshipInfo>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            relationships.Add(new RelationshipInfo(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
        }

        return relationships;
    }

    private static async Task<IReadOnlyList<ColumnInfo>> GetColumnsAsync(MySqlConnection connection, string database, string table, CancellationToken cancellationToken)
    {
        const string columnsSql = """
            SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE, NUMERIC_PRECISION, NUMERIC_SCALE
            FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_SCHEMA = @db AND TABLE_NAME = @table
            """;
        await using var cmd = new MySqlCommand(columnsSql, connection);
        cmd.Parameters.AddWithValue("@db", database);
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
        "varchar" or "char" or "string" or "text" => ColumnDataType.String,
        "tinyint" or "smallint" or "int" or "bigint" or "largeint" => ColumnDataType.Integer,
        "decimal" or "decimalv3" or "double" or "float" => ColumnDataType.Decimal,
        "date" or "datetime" or "timestamp" or "time" => ColumnDataType.Date,
        "boolean" or "bool" or "tinyint(1)" => ColumnDataType.Boolean,
        _ => ColumnDataType.Other,
    };

    public async Task<QueryExecutionResult> ExecuteQueryAsync(CompiledQuery query, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            await using var cmd = new MySqlCommand(query.Sql, connection)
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
        catch (MySqlException ex) when (ex.SqlState == "HY000" && ex.Message.Contains("timeout", StringComparison.OrdinalIgnoreCase))
        {
            throw new QueryTimeoutException(query.Sql);
        }
        catch (MySqlException ex)
        {
            throw new QueryExecutionFailedException(ex, query.Sql);
        }
    }
}
