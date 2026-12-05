namespace XPScript.Compiler;

internal readonly record struct NotesRuntimeFeatures(bool RichText, bool Mime, bool Mail)
{
    public static NotesRuntimeFeatures Full { get; } = new(true, true, true);
}