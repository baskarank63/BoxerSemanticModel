using BoxerSemanticModel.Models;
using BoxerSemanticModel.Query;
using Npgsql;

namespace BoxerSemanticModel.Data.PostgreSql;

/// <summary>Executes against PostgreSQL via Npgsql.</summary>
public sealed class PostgreSqlQueryExecutor(string connectionString) : IQueryExecutor
{
    public string ConnectionType => "PostgreSql";

    public async Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            const string sql = "SELECT datname FROM pg_database WHERE datistemplate = false AND datallowconn = true ORDER BY datname";
            await using var cmd = new NpgsqlCommand(sql, connection);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

            var names = new List<string>();
            while (await reader.ReadAsync(cancellationToken))
            {
                names.Add(reader.GetString(0));
            }

            return names;
        }
        catch (NpgsqlException ex)
        {
            throw new DatabaseUnavailableException(ex);
        }
    }

    public async Task<ModelSchema> GetSchemaAsync(string modelName, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            var tables = new List<TableInfo>();

            // Read every table name into memory and let the reader/command close (this
            // block exits) BEFORE issuing any per-table column query — Npgsql doesn't
            // allow a new command on a connection while a previous reader is still open.
            var tableNames = new List<string>();
            const string tablesSql = "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public'";
            await using (var tablesCmd = new NpgsqlCommand(tablesSql, connection))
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
        catch (NpgsqlException ex)
        {
            throw new DatabaseUnavailableException(modelName, ex);
        }
    }

    /// <summary>
    /// Discovers FK relationships via the ANSI-standard information_schema views (also used, in
    /// dialect-appropriate form, by SQL Server and MySQL) so the query compiler can auto-JOIN
    /// tables referenced together in a query.
    /// </summary>
    private static async Task<IReadOnlyList<RelationshipInfo>> GetRelationshipsAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        const string relationshipsSql = """
            SELECT kcu.table_name, kcu.column_name, kcu2.table_name, kcu2.column_name
            FROM information_schema.referential_constraints rc
            JOIN information_schema.key_column_usage kcu
                ON rc.constraint_name = kcu.constraint_name AND rc.constraint_schema = kcu.constraint_schema
            JOIN information_schema.key_column_usage kcu2
                ON rc.unique_constraint_name = kcu2.constraint_name AND rc.unique_constraint_schema = kcu2.constraint_schema
                AND kcu.ordinal_position = kcu2.ordinal_position
            WHERE kcu.table_schema = 'public' AND kcu2.table_schema = 'public'
            """;
        await using var cmd = new NpgsqlCommand(relationshipsSql, connection);

        var relationships = new List<RelationshipInfo>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            relationships.Add(new RelationshipInfo(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
        }

        return relationships;
    }

    private static async Task<IReadOnlyList<ColumnInfo>> GetColumnsAsync(NpgsqlConnection connection, string table, CancellationToken cancellationToken)
    {
        const string columnsSql = """
            SELECT column_name, data_type, is_nullable, numeric_precision, numeric_scale
            FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = @table
            """;
        await using var cmd = new NpgsqlCommand(columnsSql, connection);
        cmd.Parameters.AddWithValue("@table", table);

        var columns = new List<ColumnInfo>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var name = reader.GetString(0);
            var sqlType = reader.GetString(1);
            var isNullable = reader.GetString(2).Equals("YES", StringComparison.OrdinalIgnoreCase);
            int? precision = reader.IsDBNull(3) ? null : reader.GetInt32(3);
            int? scale = reader.IsDBNull(4) ? null : reader.GetInt32(4);
            columns.Add(new ColumnInfo(name, MapDataType(sqlType), isNullable, precision, scale));
        }

        return columns;
    }

    private static ColumnDataType MapDataType(string sqlType) => sqlType.ToLowerInvariant() switch
    {
        "character varying" or "varchar" or "character" or "char" or "text" => ColumnDataType.String,
        "smallint" or "integer" or "bigint" => ColumnDataType.Integer,
        "numeric" or "decimal" or "double precision" or "real" => ColumnDataType.Decimal,
        "date" or "timestamp" or "timestamp without time zone" or "timestamp with time zone" or "time" or "time without time zone" => ColumnDataType.Date,
        "boolean" or "bool" => ColumnDataType.Boolean,
        _ => ColumnDataType.Other,
    };

    public async Task<QueryExecutionResult> ExecuteQueryAsync(CompiledQuery query, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            await using var cmd = new NpgsqlCommand(query.Sql, connection)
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
        catch (NpgsqlException ex) when (ex.IsTransient && ex.Message.Contains("timeout", StringComparison.OrdinalIgnoreCase))
        {
            throw new QueryTimeoutException(query.Sql);
        }
        catch (NpgsqlException ex)
        {
            throw new QueryExecutionFailedException(ex, query.Sql);
        }
    }
}
