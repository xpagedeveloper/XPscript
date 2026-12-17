namespace XPScript.Compiler;

public static class UdtArrayRuntimeSource
{
    public static string ForUserTypes(string dispatch, string cloners) => Code
        .Replace("__XPSCRIPT_TYPE_CLONE_DISPATCH__", dispatch, StringComparison.Ordinal)
        .Replace("__XPSCRIPT_TYPE_CLONERS__", cloners, StringComparison.Ordinal);

    public const string Code = """
internal static class XPTypeArrayRuntime
{
    public static object? CloneValue(object? value) => value switch
    {
        __XPSCRIPT_TYPE_CLONE_DISPATCH__
        _ => value
    };

    __XPSCRIPT_TYPE_CLONERS__

    private static object? CloneArray(object? value)
    {
        if (value is null) return null;
        if (value is not LSArray source)
            throw new InvalidOperationException("Type array field does not contain an XPScript array.");
        if (!source.IsAllocated)
            return new LSArray(source.ElementType, true);

        var lower = new int[source.Rank];
        var upper = new int[source.Rank];
        for (var dimension = 1; dimension <= source.Rank; dimension++)
        {
            lower[dimension - 1] = source.LBound(dimension);
            upper[dimension - 1] = source.UBound(dimension);
        }
        var clone = new LSArray(source.ElementType, source.IsDynamic, lower, upper);
        var indexes = new int[source.Rank];
        CopyDimension(0);
        return clone;

        void CopyDimension(int dimension)
        {
            for (var index = lower[dimension]; index <= upper[dimension]; index++)
            {
                indexes[dimension] = index;
                if (dimension + 1 < source.Rank)
                {
                    CopyDimension(dimension + 1);
                    continue;
                }
                var args = indexes.Cast<object?>().ToArray();
                clone.Set(CloneValue(source.Get(args)), args);
            }
        }
    }

    public static object ReDim(object? value, string elementType, bool preserve, params object?[] upperLowerBounds)
    {
        if (upperLowerBounds.Length == 0 || upperLowerBounds.Length % 2 != 0)
            throw new InvalidOperationException("ReDim requires lower/upper bound pairs.");
        var rank = upperLowerBounds.Length / 2;
        var lower = new int[rank];
        var upper = new int[rank];
        for (var dimension = 0; dimension < rank; dimension++)
        {
            upper[dimension] = XPScriptRuntime.CInt(upperLowerBounds[dimension * 2]);
            lower[dimension] = XPScriptRuntime.CInt(upperLowerBounds[dimension * 2 + 1]);
        }
        return LSArrayRuntime.ReDim(value, elementType, preserve, lower, upper);
    }

    public static object Create(string elementType, bool dynamic, params object?[] bounds)
    {
        if (dynamic && bounds.Length == 0)
            return new LSArray(elementType, true);
        if (bounds.Length == 0 || bounds.Length % 2 != 0)
            throw new InvalidOperationException("Type array bounds must be lower/upper pairs.");

        var dimensions = bounds.Length / 2;
        var lower = new int[dimensions];
        var upper = new int[dimensions];
        for (var i = 0; i < dimensions; i++)
        {
            lower[i] = XPScriptRuntime.CInt(bounds[i * 2]);
            upper[i] = XPScriptRuntime.CInt(bounds[i * 2 + 1]);
        }
        return new LSArray(elementType, dynamic, lower, upper);
    }

    public static object CreateFixed1(string elementType, bool dynamic, object? lower, object? upper) =>
        Create(elementType, dynamic, lower, upper);
    public static object CreateFixed2(string elementType, bool dynamic, object? lower1, object? upper1, object? lower2, object? upper2) =>
        Create(elementType, dynamic, lower1, upper1, lower2, upper2);
    public static object CreateFixed3(string elementType, bool dynamic, object? lower1, object? upper1, object? lower2, object? upper2, object? lower3, object? upper3) =>
        Create(elementType, dynamic, lower1, upper1, lower2, upper2, lower3, upper3);
    public static object CreateFixed4(string elementType, bool dynamic, object? lower1, object? upper1, object? lower2, object? upper2, object? lower3, object? upper3, object? lower4, object? upper4) =>
        Create(elementType, dynamic, lower1, upper1, lower2, upper2, lower3, upper3, lower4, upper4);
    public static object CreateFixed5(string elementType, bool dynamic, object? lower1, object? upper1, object? lower2, object? upper2, object? lower3, object? upper3, object? lower4, object? upper4, object? lower5, object? upper5) =>
        Create(elementType, dynamic, lower1, upper1, lower2, upper2, lower3, upper3, lower4, upper4, lower5, upper5);
    public static object CreateFixed6(string elementType, bool dynamic, object? lower1, object? upper1, object? lower2, object? upper2, object? lower3, object? upper3, object? lower4, object? upper4, object? lower5, object? upper5, object? lower6, object? upper6) =>
        Create(elementType, dynamic, lower1, upper1, lower2, upper2, lower3, upper3, lower4, upper4, lower5, upper5, lower6, upper6);
    public static object CreateFixed7(string elementType, bool dynamic, object? lower1, object? upper1, object? lower2, object? upper2, object? lower3, object? upper3, object? lower4, object? upper4, object? lower5, object? upper5, object? lower6, object? upper6, object? lower7, object? upper7) =>
        Create(elementType, dynamic, lower1, upper1, lower2, upper2, lower3, upper3, lower4, upper4, lower5, upper5, lower6, upper6, lower7, upper7);
    public static object CreateFixed8(string elementType, bool dynamic, object? lower1, object? upper1, object? lower2, object? upper2, object? lower3, object? upper3, object? lower4, object? upper4, object? lower5, object? upper5, object? lower6, object? upper6, object? lower7, object? upper7, object? lower8, object? upper8) =>
        Create(elementType, dynamic, lower1, upper1, lower2, upper2, lower3, upper3, lower4, upper4, lower5, upper5, lower6, upper6, lower7, upper7, lower8, upper8);

    public static object? Clone(object? value)
        => CloneArray(value);
}
""";
}
