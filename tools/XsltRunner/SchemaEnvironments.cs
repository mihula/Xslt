using System.Collections.Concurrent;
using Xslt.Schema;
using Xslt.Schema.Loading;
using Xslt.Schema.Validation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace XsltRunner;

/// <summary>
/// The schema level (<c>--schema</c>, SC7): turns the <c>schema</c> elements of an environment into <see cref="XsdSchemaSet"/>s through the real loader
/// (<see cref="XsdSchemaCompiler"/> with the permissive security options of the runner) and validates the sources declared with
/// <c>validation="strict|lax"</c> through <see cref="XsdValidator"/>. Roles of the XSLT catalog: <c>stylesheet-import</c> (what the stylesheet imports;
/// <see cref="ForStylesheet"/>), <c>source-reference</c> (what validates the source documents), <c>secondary</c> (reached through another schema document,
/// never loaded as a root). A schema without a role serves both. Sets and validated trees are cached per run. Without <c>--schema</c> no instance exists.
/// </summary>
public sealed class SchemaEnvironments
{
    private readonly ConcurrentDictionary<string, Lazy<(XsdSchemaSet? Set, string? Error)>> _sets = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Lazy<(XdmDocument? Doc, string? Error)>> _validated = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The root schema documents of the environment for a purpose: with <paramref name="forStylesheet"/> only those the stylesheet imports (role <c>stylesheet-import</c> or none), else every non-secondary one.</summary>
    public static IReadOnlyList<string> SchemaFiles(XsltEnvironment env, bool forStylesheet) =>
        env.Schemas.Where(s => s.File != null && s.Role != "secondary" && (!forStylesheet || s.Role is "" or "stylesheet-import"))
            .Select(s => Path.GetFullPath(Path.Combine(env.BaseDir, s.File!.Replace('/', Path.DirectorySeparatorChar)))).ToList();

    /// <summary>The set that validates source documents (all non-secondary schemas), or null when there is none. A schema that does not compile is an <see cref="EnvError"/>.</summary>
    public XsdSchemaSet? ForSources(XsltEnvironment env) => Get(SchemaFiles(env, false));

    /// <summary>The set the stylesheet imports (<c>stylesheet-import</c> role), or null when there is none.</summary>
    public XsdSchemaSet? ForStylesheet(XsltEnvironment env) => Get(SchemaFiles(env, true));

    private XsdSchemaSet? Get(IReadOnlyList<string> files)
    {
        if (files.Count == 0) return null;
        var (set, error) = _sets.GetOrAdd(string.Join('|', files), _ => new Lazy<(XsdSchemaSet?, string?)>(() => Compile(files))).Value;
        return set ?? throw new EnvError(error!);
    }

    /// <summary>Loads and compiles the schema documents with the loader of SC3 (full checking, permissive security: the suite is trusted input).</summary>
    public static (XsdSchemaSet? Set, string? Error) Compile(IReadOnlyList<string> files)
    {
        try
        {
            var compiler = new XsdSchemaCompiler { Security = SchemaSecurityOptions.Permissive }.UseFullChecking();
            foreach (var f in files) compiler.Load(new Uri(f));
            var result = compiler.Compile();
            if (result.HasErrors)
            {
                var first = result.Errors.First();
                return (null, $"schema '{Path.GetFileName(files[0])}' does not compile: {first.Code}: {first.Message}");
            }
            return (result.Schemas, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return (null, $"schema '{Path.GetFileName(files[0])}' cannot be loaded: {ex.Message}");
        }
    }

    /// <summary>
    /// The validated, annotated copy of a source (assessment in the source's mode). An invalid document is an <see cref="EnvError"/> (the environment is
    /// broken, not the engine). The cache key is the source (file or inline content), the mode and the schema files.
    /// </summary>
    public INode Validate(XsltEnvironment env, EnvSource src, INode node)
    {
        if (node is not XdmNode xdm) throw new EnvError("validated source: node is not an XDM node");
        var set = ForSources(env);
        var key = env.SetFile + "|" + env.BaseDir + "|" + (src.File ?? src.Content) + "|" + src.Select + "|" + src.Validation + "|" + string.Join('|', SchemaFiles(env, false));
        var (doc, error) = _validated.GetOrAdd(key, _ => new Lazy<(XdmDocument?, string?)>(() => ValidateCore(xdm, src.Validation!, set ?? XsdSchemaSet.Empty))).Value;
        return doc?.Root ?? throw new EnvError(error!);
    }

    private static (XdmDocument? Doc, string? Error) ValidateCore(XdmNode node, string mode, XsdSchemaSet set)
    {
        var options = new SchemaValidatorOptions
        {
            Mode = mode == "lax" ? ValidationMode.Lax : ValidationMode.Strict,
            AllowSchemaLocationHints = true,
            Security = SchemaSecurityOptions.Permissive,
            StripElementOnlyWhitespace = true,   // XDM: insignificant whitespace of element-only content is not in the tree
        };
        var result = new XsdValidator(set, options).Validate(node, options.Mode);
        if (result.Validity == Validity.Invalid)
        {
            var first = result.Errors.FirstOrDefault();
            return (null, $"validated source is invalid: {first?.Code}: {first?.Message}");
        }
        return (result.Document, null);
    }
}
