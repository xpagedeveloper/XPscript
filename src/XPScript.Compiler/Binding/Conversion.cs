namespace XPScript.Compiler.Binding;

public enum ConversionKind
{
    None,
    Identity,
    NumericWidening,
    NumericNarrowing,
    ToVariant,
    FromVariant,
    ToObject,
    ReferenceUpcast,
    EmptyToVariant,
    NullToVariant,
    NothingToVariant,
    NothingToObject
}

public readonly record struct Conversion(ConversionKind Kind)
{
    public bool Exists => Kind != ConversionKind.None;
    public bool IsIdentity => Kind == ConversionKind.Identity;
    public bool IsImplicit => Exists;

    public static Conversion Classify(XpTypeSymbol source, XpTypeSymbol target)
    {
        if (source.RuntimeType == target.RuntimeType &&
            string.Equals(source.Name, target.Name, StringComparison.OrdinalIgnoreCase))
            return new Conversion(ConversionKind.Identity);

        if (AstXmlSupport.IsUpcast(source.Name, target.Name))
            return new Conversion(ConversionKind.ReferenceUpcast);

        // EMPTY and NULL are Variant states. NOTHING is exclusively an object-reference state.
        if (source.IsNothing)
            if (target.IsVariant)
                return new Conversion(ConversionKind.NothingToVariant);
            else
                return target.IsObject || (target.RuntimeType == typeof(object) && !target.IsVariant && !target.IsEmpty && !target.IsNull && !target.IsNothing)
                    ? new Conversion(ConversionKind.NothingToObject)
                    : new Conversion(ConversionKind.None);
        if (source.IsEmpty)
            return target.IsVariant ? new Conversion(ConversionKind.EmptyToVariant) : new Conversion(ConversionKind.None);
        if (source.IsNull)
            return target.IsVariant ? new Conversion(ConversionKind.NullToVariant) : new Conversion(ConversionKind.None);

        // Variant is XPscript's dynamic value carrier. Values can flow into and out of
        // Variant; the latter remains a runtime-checked conversion.
        if (target.IsVariant)
            return new Conversion(ConversionKind.ToVariant);
        if (source.IsVariant)
            return new Conversion(ConversionKind.FromVariant);

        // Object is an object-reference target, not a dynamic scalar container.
        // Only reference-shaped values can flow into it implicitly.
        if (target.IsObject)
            return source.RuntimeType == typeof(object) || (!source.RuntimeType.IsValueType && source.RuntimeType != typeof(string))
                ? new Conversion(ConversionKind.ToObject)
                : new Conversion(ConversionKind.None);

        // Object cannot implicitly flow back to a concrete/user type. That requires
        // object-reference semantics (Set/cast) rather than Variant-style coercion.
        if (source.IsObject || source.RuntimeType == typeof(object) || target.RuntimeType == typeof(object))
            return new Conversion(ConversionKind.None);

        if (source.RuntimeType == typeof(long) && target.RuntimeType == typeof(double))
            return new Conversion(ConversionKind.NumericWidening);
        if (source.RuntimeType == typeof(float) && target.RuntimeType == typeof(double))
            return new Conversion(ConversionKind.NumericWidening);
        if (target.RuntimeType == typeof(decimal) && source.RuntimeType is { } integralType &&
            (integralType == typeof(byte) || integralType == typeof(int) || integralType == typeof(long) || integralType == typeof(double)))
            return new Conversion(ConversionKind.NumericWidening);
        if (target.RuntimeType == typeof(byte) && source.RuntimeType is { } numericType &&
            (numericType == typeof(long) || numericType == typeof(double)))
            return new Conversion(ConversionKind.NumericNarrowing);

        return new Conversion(ConversionKind.None);
    }
}
