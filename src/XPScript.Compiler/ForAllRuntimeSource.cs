namespace XPScript.Compiler;

/// <summary>The normal/AST enumerable contract, including native LSArray values.</summary>
internal static class ForAllRuntimeSource
{
    public const string Code = """
internal static class LSForAllRuntime
{
    public static System.Collections.IEnumerable Enumerate(object? value, bool variantValue = false)
    {
        if (variantValue)
        {
            if (value is LSArray xpArray) { foreach (var item in EnumerateXpArray(xpArray)) yield return item; yield break; }
            if (value is System.Array managedArray) { foreach (var item in EnumerateManagedArray(managedArray)) yield return item; yield break; }
            if (value is XPScriptJsonArray jsonArray) { foreach (var item in jsonArray) yield return item; yield break; }
            yield return value;
            yield break;
        }
        if (value is null) yield break;
        if (value is string) throw new XPScriptRuntimeException(13, "ForAll requires a list, array, or enumerable value.");
        if (value is LSArray array) { foreach (var item in EnumerateXpArray(array)) yield return item; yield break; }
        if (value is System.Array managed) { foreach (var item in EnumerateManagedArray(managed)) yield return item; yield break; }
        if (value is System.Collections.IEnumerable enumerable)
        {
            foreach (var item in enumerable) yield return item;
            yield break;
        }
        throw new XPScriptRuntimeException(13, "ForAll requires a list, array, or enumerable value.");
    }

    private static System.Collections.Generic.IEnumerable<object?> EnumerateXpArray(LSArray array)
    {
        if (!array.IsAllocated) yield break;
        if (array.Rank == 1)
        {
            for (var index = array.LBound(); index <= array.UBound(); index++)
                yield return array.Get(new object?[] { index });
            yield break;
        }
        var indices = new int[array.Rank];
        for (var rowIndex = array.LBound(1); rowIndex <= array.UBound(1); rowIndex++)
        {
            indices[0] = rowIndex;
            var row = new System.Collections.Generic.List<object?>();
            AddXpArrayCells(array, indices, 1, row);
            yield return row.ToArray();
        }
    }

    private static void AddXpArrayCells(LSArray array, int[] indices, int dimension, System.Collections.Generic.List<object?> row)
    {
        for (var index = array.LBound(dimension + 1); index <= array.UBound(dimension + 1); index++)
        {
            indices[dimension] = index;
            if (dimension + 1 == array.Rank) row.Add(array.Get(System.Array.ConvertAll(indices, item => (object?)item)));
            else AddXpArrayCells(array, indices, dimension + 1, row);
        }
    }

    private static System.Collections.Generic.IEnumerable<object?> EnumerateManagedArray(System.Array array)
    {
        if (array.Rank == 1)
        {
            foreach (var item in array) yield return item;
            yield break;
        }
        var indices = new int[array.Rank];
        for (var rowIndex = array.GetLowerBound(0); rowIndex <= array.GetUpperBound(0); rowIndex++)
        {
            indices[0] = rowIndex;
            var row = new System.Collections.Generic.List<object?>();
            AddManagedArrayCells(array, indices, 1, row);
            yield return row.ToArray();
        }
    }

    private static void AddManagedArrayCells(System.Array array, int[] indices, int dimension, System.Collections.Generic.List<object?> row)
    {
        for (var index = array.GetLowerBound(dimension); index <= array.GetUpperBound(dimension); index++)
        {
            indices[dimension] = index;
            if (dimension + 1 == array.Rank) row.Add(array.GetValue(indices));
            else AddManagedArrayCells(array, indices, dimension + 1, row);
        }
    }
}
""";
}
