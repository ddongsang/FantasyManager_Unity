namespace FantasyManager.Data
{
    // Static-table row markers (meta-ui S4-0, generic static-data lookup).
    // Every static table row DTO implements ITableRow so IGameDataProvider can
    // serve it through GetRows<T>(); tables with one unique lookup key also
    // implement a keyed variant so GetById<T>/GetByKey<T> are compile-time
    // checked (asking GetById for a string-keyed row does not compile).
    //
    // DTOs implement RowKey EXPLICITLY, returning their existing key field
    // (e.g. `int IIntKeyedRow.RowKey => Id;`). JsonUtility serializes fields
    // only, never properties — the CSV/JSON schema is unchanged.

    /// <summary>Marker for a static-data table row served by IGameDataProvider.GetRows&lt;T&gt;().</summary>
    public interface ITableRow { }

    /// <summary>Row with a unique int key — looked up via IGameDataProvider.GetById&lt;T&gt;().</summary>
    public interface IIntKeyedRow : ITableRow
    {
        int RowKey { get; }
    }

    /// <summary>
    /// Row with a unique string key — looked up via IGameDataProvider.GetByKey&lt;T&gt;().
    /// Keys compare ordinal / case-sensitive (Dictionary default comparer).
    /// </summary>
    public interface IStringKeyedRow : ITableRow
    {
        string RowKey { get; }
    }
}
