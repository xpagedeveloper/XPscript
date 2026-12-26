namespace XPScript.Compiler;

internal sealed class UIListViewCallbackRuntimePostProcessor
{
    public string Transform(string generated)
    {
        ArgumentNullException.ThrowIfNull(generated);
        return generated;
    }
}
