using System.Runtime.CompilerServices;
using Xslt.XPath.Schema;

namespace Xslt.Transform.Output;

/// <summary>
/// SC9: creates the annotation-aware sinks. The methods are <c>NoInlining</c> and the only place that names <see cref="AnnotatingTreeSink"/> and
/// <see cref="PreservingSink"/> on the paths the default configuration runs, so the runtime loads those types only when a schema-aware stylesheet
/// needs them (loading a type allocates a little: the default path must allocate exactly as before).
/// </summary>
internal static class AnnotationFactory
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static TreeSink NewTree(string? baseUri, bool standaloneRoot) => new AnnotatingTreeSink(baseUri, standaloneRoot);

    /// <summary>SC11b: the final result sink that keeps annotations (only a schema-aware stylesheet gets here).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Xslt.Transform.Serialization.IFinalResultSink NewFinal(string? baseUri) => new Xslt.Transform.Serialization.AnnotatingFinalResultSink(baseUri);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IResultSink Preserving(IResultSink inner, int contentDepth, ISchemaType? rootElementType) => new PreservingSink(inner, contentDepth, rootElementType);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void FreeTypedAttribute(TreeSink tree, Xslt.XPath.Xdm.QName name, string value, ISchemaType type) => ((AnnotatingTreeSink)tree).FreeTypedAttribute(name, value, type);
}
