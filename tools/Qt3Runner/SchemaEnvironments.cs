using System.Collections.Concurrent;
using Xslt.Schema;
using Xslt.Schema.Loading;
using Xslt.Schema.Validation;
using Xslt.XPath.Xdm.Nodes;

namespace Qt3Runner;

/// <summary>
/// The schema level (<c>--schema</c>, SC7): turns the <c>schema</c> elements of an environment into an <see cref="XsdSchemaSet"/> through the real loader
/// (<see cref="XsdSchemaCompiler"/> with the permissive security options of the runner) and validates the sources declared with
/// <c>validation="strict|lax"</c> through <see cref="XsdValidator"/>. Sets and validated trees are cached (the same schema file list or the same source
/// document with the same mode is built once per run). Without <c>--schema</c> no instance of this class exists and the runner behaves exactly as before.
/// </summary>
public sealed class SchemaEnvironments
{
    private readonly ConcurrentDictionary<string, Lazy<(XsdSchemaSet? Set, string? Error)>> _sets = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Lazy<(XdmDocument? Doc, string? Error)>> _validated = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Roles whose document is only reached through another schema document (include/import); loading them as roots would register them twice.</summary>
    public static bool IsRoot(SchemaRef s) => s.File != null && !string.Equals(s.Role, "secondary", StringComparison.Ordinal);

    /// <summary>The absolute paths of the environment's root schema documents, in catalog order.</summary>
    public static IReadOnlyList<string> SchemaFiles(QtEnvironment env) =>
        env.Schemas.Where(IsRoot).Select(s => Path.GetFullPath(Path.Combine(env.BaseDir, s.File!.Replace('/', Path.DirectorySeparatorChar)))).ToList();

    /// <summary>The schema set of the environment, or null when it has no root schema document. A schema that does not compile is an <see cref="EnvError"/>.</summary>
    public XsdSchemaSet? For(QtEnvironment env)
    {
        var files = SchemaFiles(env);
        bool json = env.Schemas.Any(s => s.File == null && s.Uri == BuiltInSchemas.FunctionsNamespace);   // named by URI only: the driver supplies it (SC11c)
        if (files.Count == 0 && !json) return null;
        var (set, error) = _sets.GetOrAdd(string.Join('|', files) + (json ? "|json" : ""), _ => new Lazy<(XsdSchemaSet?, string?)>(() => Compile(files, json))).Value;
        return set ?? throw new EnvError(error!);
    }

    /// <summary>The schema set of a test without an environment schema that needs schema machinery: an empty set (built-in types only), which makes the context schema aware (SC11c).</summary>
    public static XsdSchemaSet Empty => XsdSchemaSet.Empty;

    private readonly Lazy<XsdSchemaSet?> _json = new(() => Compile([], functionsJsonSchema: true).Set);

    /// <summary>The set of a test that needs schema machinery but names no schema file: the schema of the JSON vocabulary when the query mentions the functions namespace (an <c>import schema</c> of it), else <see cref="Empty"/>.</summary>
    public XsdSchemaSet Implicit(string? query) =>
        query != null && query.Contains(BuiltInSchemas.FunctionsNamespace, StringComparison.Ordinal) ? _json.Value ?? Empty : Empty;

    /// <summary>True for a query that uses <c>import schema</c> or a <c>validate</c> expression (some catalog tests do not declare the schema features).</summary>
    public static bool UsesSchemaSyntax(string? query) =>
        query != null && (query.Contains("import schema", StringComparison.Ordinal) || ValidateSyntax.IsMatch(query));

    private static readonly System.Text.RegularExpressions.Regex ValidateSyntax = new(@"\bvalidate\s*(\{|lax\b|strict\b|type\b)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Loads and compiles the schema documents with the loader of SC3 (full checking, permissive security: the suite is trusted input).</summary>
    public static (XsdSchemaSet? Set, string? Error) Compile(IReadOnlyList<string> files, bool functionsJsonSchema = false)
    {
        try
        {
            var compiler = new XsdSchemaCompiler { Security = SchemaSecurityOptions.Permissive }.UseFullChecking();
            foreach (var f in files) compiler.Load(new Uri(f));
            if (functionsJsonSchema) compiler.Add(BuiltInSchemas.JsonSchema());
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
    /// The validated, annotated copy of a source document (assessment of the document element in the source's mode). An invalid document is an
    /// <see cref="EnvError"/> (the environment is broken, not the engine); the cache key is the file, the mode and the schema files.
    /// </summary>
    public XdmNode Validate(QtEnvironment env, EnvSource src, XdmNode document, XsdSchemaSet? set)
    {
        var schemaKey = string.Join('|', SchemaFiles(env));
        var key = Path.GetFullPath(Path.Combine(env.BaseDir, (src.File ?? "").Replace('/', Path.DirectorySeparatorChar))) + "|" + src.Uri + "|" + src.Validation + "|" + schemaKey;
        var (doc, error) = _validated.GetOrAdd(key, _ => new Lazy<(XdmDocument?, string?)>(() => ValidateCore(document, src.Validation!, set ?? XsdSchemaSet.Empty))).Value;
        return doc?.Root ?? throw new EnvError(error!);
    }

    private static (XdmDocument? Doc, string? Error) ValidateCore(XdmNode document, string mode, XsdSchemaSet set)
    {
        var options = new SchemaValidatorOptions
        {
            Mode = mode == "lax" ? ValidationMode.Lax : ValidationMode.Strict,
            AllowSchemaLocationHints = true,
            Security = SchemaSecurityOptions.Permissive,
            StripElementOnlyWhitespace = true,   // the catalog assumes construction from the PSVI: insignificant whitespace is not in the tree
        };
        var result = new XsdValidator(set, options).Validate(document, options.Mode);
        if (result.Validity == Validity.Invalid)
        {
            var first = result.Errors.FirstOrDefault();
            return (null, $"validated source is invalid: {first?.Code}: {first?.Message}");
        }
        return (result.Document, null);
    }
}
