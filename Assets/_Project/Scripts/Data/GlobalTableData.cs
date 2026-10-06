using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Global-domain static data (static-data-pipeline spec §3.4) —
    /// ConstantTable. RowName(---) is a string Key here (the one exception
    /// to the "int Id" convention every other table uses), because UE
    /// authored constants by FName key, not row index.
    /// </summary>
    [Serializable]
    public class ConstantData : IStringKeyedRow
    {
        public string Key;                // csv ---
        public long IntValue;             // long (safety headroom, UE inherited); GetConstant<int> downcasts
        public float FloatValue;
        public string StringValue;

        // Keyed for registry completeness; GetConstant<T> stays the API for constants.
        string IStringKeyedRow.RowKey => Key;
    }

    [Serializable]
    public class ConstantTable
    {
        public List<ConstantData> rows;
    }
}
