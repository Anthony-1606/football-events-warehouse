using System.Data;

namespace FootballEvents.Ingestion;

/// <summary>
/// Describes the columns of a staging table once, then turns rows into a <see cref="DataTable"/> with those columns.
/// Each column's type comes from the lambda's return type (int? becomes an int column that allows nulls), so the
/// same table works for SqlBulkCopy, for a table-valued parameter and for row-by-row inserts.
/// </summary>
internal sealed class TableBuilder<T>(string tableName)
{
    private readonly List<(string Name, Type Type, Func<T, object?> Value)> _columns = [];

    public TableBuilder<T> Column<TValue>(string name, Func<T, TValue> value)
    {
        var type = Nullable.GetUnderlyingType(typeof(TValue)) ?? typeof(TValue);
        _columns.Add((name, type, row => value(row)));
        return this;
    }

    public DataTable Build(IEnumerable<T> rows)
    {
        var table = new DataTable(tableName);
        foreach (var (name, type, _) in _columns)
        {
            table.Columns.Add(name, type);
        }

        foreach (var row in rows)
        {
            table.Rows.Add(_columns.Select(column => column.Value(row) ?? DBNull.Value).ToArray());
        }

        return table;
    }
}
