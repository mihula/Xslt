using System.Xml.Linq;
using Xslt.Transform.Grouping;
using Xslt.Transform.Instructions;
using Xslt.Transform.Keys;
using Xslt.Transform.Runtime;
using Xslt.Transform.Serialization;
using Xslt.Transform.Sorting;
using Xslt.Transform.Templates;
using Xslt.Transform.Variables;
using Xslt.Transform.Whitespace;

namespace Xslt.Transform.Compilation;

internal delegate Instruction InstructionFactory(CompileContext cc, XElement element, Scope scope);

internal delegate void DeclarationHandler(CompileContext cc, Declaration declaration, Scope scope);

/// <summary>
/// The one place where XSLT elements are mapped to their compilers. Each feature area registers their instructions and declarations
/// by adding lines to the Register method of their own partial file (InstructionRegistry.Core30.cs, .Modes.cs and so on), so that no two packages edit
/// the same lines; nothing else in the compiler needs to change. Instructions and declarations that exist only in XSLT 3.0 are
/// declared in the version-tagged <see cref="Static.XsltSchema"/>; in XSLT 2.0 mode the registry treats them as unknown.
/// </summary>
internal static partial class InstructionRegistry
{
    private static readonly Dictionary<string, InstructionFactory> Instructions = [];
    private static readonly Dictionary<string, DeclarationHandler> Declarations = [];

    static InstructionRegistry()
    {
        // ---- instructions (append only) ----
        Instruction("apply-templates", ApplyTemplatesInstruction.Compile);
        Instruction("apply-imports", NextRuleInstruction.CompileApplyImports);
        Instruction("next-match", NextRuleInstruction.CompileNextMatch);
        Instruction("attribute", AttributeInstruction.Compile);
        Instruction("call-template", CallTemplateInstruction.Compile);
        Instruction("choose", ChooseInstruction.Compile);
        Instruction("comment", CommentInstruction.Compile);
        Instruction("copy", CopyInstruction.Compile);
        Instruction("copy-of", CopyOfInstruction.Compile);
        Instruction("document", DocumentInstruction.Compile);
        Instruction("namespace", NamespaceInstruction.Compile);
        Instruction("element", ElementInstruction.Compile);
        Instruction("for-each", ForEachInstruction.Compile);
        Instruction("if", IfInstruction.Compile);
        Instruction("message", MessageInstruction.Compile);
        Instruction("number", Formatting.NumberInstruction.Compile);
        Instruction("processing-instruction", ProcessingInstructionInstruction.Compile);
        Instruction("result-document", ResultDocumentInstruction.Compile);
        Instruction("sequence", SequenceInstruction.Compile);
        Instruction("text", TextInstruction.CompileXslText);
        Instruction("value-of", ValueOfInstruction.Compile);
        Instruction("variable", VariableInstruction.Compile);
        Instruction("analyze-string", Text.AnalyzeStringInstruction.Compile);
        Instruction("for-each-group", ForEachGroupInstruction.Compile);
        Instruction("perform-sort", PerformSortInstruction.Compile);
        Instruction("sort", SortInstruction.Compile);                     // (misplaced xsl:sort: static error)

        // ---- top-level declarations (append only) ----
        Declaration("attribute-set", AttributeSet.CompileDeclaration);
        Declaration("namespace-alias", Static.NamespaceAliasTable.CompileDeclaration);
        Declaration("decimal-format", Formatting.DecimalFormats.CompileDeclaration);
        Declaration("output", OutputCollector.CompileOutput);
        Declaration("character-map", OutputCollector.CompileCharacterMap);
        Declaration("function", Functions.User.UserFunctions.Compile);
        Declaration("param", GlobalVariable.CompileDeclaration);
        Declaration("preserve-space", SourceWhitespaceRules.CompileDeclaration);
        Declaration("strip-space", SourceWhitespaceRules.CompileDeclaration);
        Declaration("template", TemplateDeclaration.Compile);
        Declaration("variable", GlobalVariable.CompileDeclaration);
        Declaration("key", KeyDefinition.Compile);

        // ---- XSLT 3.0 packages: one call per package, each in its own partial file ----
        RegisterCore30(); RegisterModes(); RegisterControlFlow(); RegisterMapsAndArrays(); RegisterAccumulators(); RegisterMergeAndEvaluate(); RegisterPackages(); RegisterSerialization(); RegisterSC8(); RegisterSC9();
    }

    // Indexer assignment, not Add: a later package that registers an existing name replaces it instead of failing the type initializer.
    private static void Instruction(string name, InstructionFactory factory) => Instructions[name] = factory;

    private static void Declaration(string name, DeclarationHandler handler) => Declarations[name] = handler;

    /// <summary>True if an XSLT instruction with this local name is implemented (what <c>element-available()</c> reports).</summary>
    public static bool HasInstruction(string local, XsltProcessorVersion mode) =>
        (Instructions.ContainsKey(local) || (mode == XsltProcessorVersion.Xslt30 && Declarations.ContainsKey(local))) && Exists(local, mode);   // 3.0: element-available is true for declarations such as xsl:key

    /// <summary>False if the schema says the element is newer than the processor mode (an XSLT 3.0 element in XSLT 2.0 mode is unknown).</summary>
    private static bool Exists(string local, XsltProcessorVersion mode) => !Static.XsltSchema.TryGet(local, out var spec) || Static.XsltSchema.Known(spec.Since, mode);

    // XSLT 2.0 elements that exist but are not implemented yet: reported as such instead of as unknown elements.
    private static readonly HashSet<string> KnownInstructions =
    [
        "analyze-string", "apply-imports", "character-map", "document", "fallback", "for-each-group", "key", "matching-substring",
        "namespace", "next-match", "non-matching-substring", "number", "perform-sort", "sort", "with-param",
    ];

    private static readonly HashSet<string> KnownDeclarations =
    [
        "decimal-format", "function", "import-schema", "key", "namespace-alias",
    ];

    public static Instruction CompileInstruction(CompileContext cc, XElement element, Scope scope)
    {
        string local = element.Name.LocalName;
        if (Instructions.TryGetValue(local, out var factory) && Exists(local, cc.Options.ProcessorVersion)) return factory(cc, element, scope);
        if (KnownInstructions.Contains(local))
            throw new XsltStaticException("XTSE0010", $"xsl:{local} is not implemented yet");
        throw new XsltStaticException("XTSE0010", $"Unknown XSLT element xsl:{local}");
    }

    public static void CompileDeclaration(CompileContext cc, Declaration declaration, Scope scope)
    {
        var el = declaration.Element;
        if (el.Name.Namespace == XsltNs.Xsl)
        {
            string local = el.Name.LocalName;
            if (Declarations.TryGetValue(local, out var handler) && Exists(local, cc.Options.ProcessorVersion)) { handler(cc, declaration, scope); return; }
            if (KnownDeclarations.Contains(local))
                throw new XsltStaticException("XTSE0010", $"xsl:{local} is not implemented yet");
            throw new XsltStaticException("XTSE0010", $"xsl:{local} is not allowed as a top-level element");
        }
        // Elements from other namespaces are user-defined data elements and are ignored; no namespace is an error.
        if (el.Name.Namespace == XNamespace.None)
            throw new XsltStaticException("XTSE0130", $"The top-level element '{el.Name.LocalName}' is not in a namespace");
    }
}
