using System.Data;
using Microsoft.Data.SqlClient;

namespace FootballEvents.Ingestion;

/// <summary>
/// How rows travel from .NET into the stg tables. The load always uses bulk copy; bench-load compares the three
/// strategies on the same rows, because the only thing they change is the transport.
/// </summary>
internal interface IStagingWriter
{
    Task WriteAsync(SqlConnection connection, IReadOnlyList<DataTable> tables, CancellationToken cancellationToken);
}

internal static class StagingWriters
{
    public static IReadOnlyList<string> Names { get; } = ["rowbyrow", "tvp", "bulkcopy"];

    public static IStagingWriter? Create(string? name) => name switch
    {
        "rowbyrow" => new RowByRowStagingWriter(),
        "tvp" => new TvpStagingWriter(),
        "bulkcopy" => new BulkCopyStagingWriter(),
        _ => null,
    };
}

/// <summary>
/// SqlBulkCopy: rows are streamed to the server in the bulk-load protocol, one call per table.
/// </summary>
internal sealed class BulkCopyStagingWriter : IStagingWriter
{
    public async Task WriteAsync(SqlConnection connection, IReadOnlyList<DataTable> tables, CancellationToken cancellationToken)
    {
        foreach (var table in tables.Where(t => t.Rows.Count > 0))
        {
            // No TableLock option: on the clustered stg tables it would take an exclusive table lock and make
            // matches loading in parallel wait for each other.
            using var bulkCopy = new SqlBulkCopy(connection) { DestinationTableName = table.TableName };

            // Map by name, so the column order in C# does not have to match the table.
            foreach (DataColumn column in table.Columns)
            {
                bulkCopy.ColumnMappings.Add(column.ColumnName, column.ColumnName);
            }

            await bulkCopy.WriteToServerAsync(table, cancellationToken);
        }
    }
}

/// <summary>
/// Table-valued parameter: the whole table goes to the server as one parameter of one INSERT ... SELECT.
/// </summary>
internal sealed class TvpStagingWriter : IStagingWriter
{
    public async Task WriteAsync(SqlConnection connection, IReadOnlyList<DataTable> tables, CancellationToken cancellationToken)
    {
        foreach (var table in tables.Where(t => t.Rows.Count > 0))
        {
            var columns = string.Join(", ", table.Columns.Cast<DataColumn>().Select(c => c.ColumnName));

#pragma warning disable CA2100 // Table and column names come from StagingTables, never from input.
            await using var command = new SqlCommand($"INSERT INTO {table.TableName} ({columns}) SELECT {columns} FROM @Rows;", connection);
#pragma warning restore CA2100

            // stg.Event is filled from a stg.EventRows table type, and so on (0008_tvp_table_types.sql).
            // A DataTable is matched to the table type by column position, not by name.
            command.Parameters.Add(new SqlParameter("@Rows", SqlDbType.Structured) { TypeName = table.TableName + "Rows", Value = table });
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}

/// <summary>
/// One parameterized INSERT per row: the classic approach, with one network round trip per row.
/// </summary>
internal sealed class RowByRowStagingWriter : IStagingWriter
{
    public async Task WriteAsync(SqlConnection connection, IReadOnlyList<DataTable> tables, CancellationToken cancellationToken)
    {
        // One transaction for all the rows, so the benchmark measures round trips, not one log flush per row.
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

        foreach (var table in tables)
        {
            var columns = table.Columns.Cast<DataColumn>().ToList();
            var names = string.Join(", ", columns.Select(c => c.ColumnName));
            var values = string.Join(", ", columns.Select(c => "@" + c.ColumnName));

#pragma warning disable CA2100 // Table and column names come from StagingTables, never from input.
            await using var command = new SqlCommand($"INSERT INTO {table.TableName} ({names}) VALUES ({values});", connection, transaction);
#pragma warning restore CA2100

            var parameters = columns.Select(c => command.Parameters.Add(CreateParameter(c))).ToList();
            foreach (DataRow row in table.Rows)
            {
                for (var i = 0; i < parameters.Count; i++)
                {
                    parameters[i].Value = row[i];
                }

                await command.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }

    // Fixed types and sizes give every execution the same parameter declarations, so SQL Server compiles each
    // INSERT once and reuses the plan. Inferring them from each value (decimal(4,2), then decimal(5,2), ...)
    // would compile a new plan for many rows and make this strategy look slower than it is.
    private static SqlParameter CreateParameter(DataColumn column)
    {
        var name = "@" + column.ColumnName;
        return Type.GetTypeCode(column.DataType) switch
        {
            TypeCode.Int32 => new SqlParameter(name, SqlDbType.Int),
            TypeCode.Int16 => new SqlParameter(name, SqlDbType.SmallInt),
            TypeCode.Byte => new SqlParameter(name, SqlDbType.TinyInt),
            TypeCode.Boolean => new SqlParameter(name, SqlDbType.Bit),
            // Wide enough for every decimal column: at most 4 integer digits (Duration) and 6 decimals.
            TypeCode.Decimal => new SqlParameter(name, SqlDbType.Decimal) { Precision = 10, Scale = 6 },
            TypeCode.String => new SqlParameter(name, SqlDbType.NVarChar, -1),
            TypeCode.DateTime => new SqlParameter(name, SqlDbType.Date),
            _ when column.DataType == typeof(Guid) => new SqlParameter(name, SqlDbType.UniqueIdentifier),
            _ when column.DataType == typeof(TimeSpan) => new SqlParameter(name, SqlDbType.Time),
            _ => throw new NotSupportedException($"No SQL type for column {column.ColumnName} of type {column.DataType}."),
        };
    }
}
